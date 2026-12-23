using System.Globalization;
using System.Text;

namespace TypelessCore;

/// <summary>
/// A website with settings of its own (WO-209): an <see cref="AppProfile"/> whose app is "site:" and a host
/// ("site:mail.google.com"). Neither a bundle ID nor an executable's name can hold a colon, so a version from before
/// websites keeps such a profile and never runs it. This is what turns an address into its host, what says which
/// website's settings a host gets, and what says when a browser is asked for its address at all: only while there is a
/// website, and only a browser named here. As macOS' <c>WebSite</c>; <c>testdata/website-cases.json</c> keeps the two the same.
/// </summary>
public static class WebSite
{
    /// <summary>What a website's <see cref="AppProfile.App"/> starts with; its host follows.</summary>
    public const string Prefix = "site:";

    /// <summary>
    /// How long a browser has to give its address, from the start of the recording. The start never waits for it: the
    /// recording runs on, with the browser's own settings, and an answer after this is dropped.
    /// </summary>
    public const double Deadline = 0.3;

    /// <summary>Why a text names no website.</summary>
    public enum Problem
    {
        /// <summary>Nothing was typed.</summary>
        Empty,
        /// <summary>An address, but not a website's ("file:", "mailto:", "chrome:").</summary>
        NotWeb,
        /// <summary>One word, which no website is called by ("gmail").</summary>
        Incomplete,
        /// <summary>No host can be called that.</summary>
        Invalid,
    }

    /// <summary>
    /// The host a typed or pasted address names, in the form it's kept and compared in (lower case, an international name
    /// as "xn--…"), without "www.", port, path and user; or why it names none.
    /// </summary>
    public static (string? Host, Problem? Problem) Parse(string? text)
    {
        var rest = (text ?? "").Trim();
        if (rest.Length == 0) return (null, Problem.Empty);
        var named = false;
        if (Scheme(rest) is { } scheme)
        {
            if (scheme is not ("http" or "https")) return (null, Problem.NotWeb);
            rest = rest[(scheme.Length + 1)..].TrimStart('/', '\\');
            named = true;
        }
        else if (rest.StartsWith("//", StringComparison.Ordinal))
        {
            rest = rest[2..];
            named = true;
        }
        var end = rest.IndexOfAny(['/', '\\', '?', '#']);
        if (end >= 0) rest = rest[..end];
        rest = rest[(rest.LastIndexOf('@') + 1)..];
        var colon = rest.IndexOf(':');
        if (colon >= 0)
        {
            // More than one is an IPv6 address, which has no name to give settings to.
            if (!rest[(colon + 1)..].All(char.IsAsciiDigit)) return (null, Problem.Invalid);
            rest = rest[..colon];
        }
        if (Canonical(rest) is not { } host) return (null, Problem.Invalid);
        if (host.StartsWith("www.", StringComparison.Ordinal) && host.IndexOf('.', 4) > 0) host = host[4..];
        if (!named && !host.Contains('.') && host != "localhost") return (null, Problem.Incomplete);
        return (host, null);
    }

    /// <summary>The host of <paramref name="address"/>, as <see cref="Parse"/> gives it; null for none.</summary>
    public static string? Host(string? address) => Parse(address).Host;

    /// <summary>A host as it's shown: an international name in its own letters.</summary>
    public static string Shown(string host) => string.Join('.', host.Split('.').Select(label =>
        label.StartsWith("xn--", StringComparison.Ordinal) && Decoded(label[4..]) is { } text && Canonical(text) == label ? text : label));

    /// <summary>The host a profile's app names; null for an app's profile.</summary>
    public static string? HostOf(string app)
    {
        var text = app.Trim();
        if (!IsSite(text)) return null;
        var host = text[Prefix.Length..];
        return Host("http://" + host) == host ? host : null;
    }

    /// <summary>Whether a profile's app is a website's, even one no host can be read from.</summary>
    public static bool IsSite(string app) => app.TrimStart().StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>A website's new profile, for a host <see cref="Parse"/> gave.</summary>
    public static AppProfile NewProfile(string host) => new() { App = Prefix + host, Name = Shown(host) };

    /// <summary>
    /// Whether settings for <paramref name="rule"/> count for <paramref name="host"/>: its own, and its subdomains'
    /// ("google.com" for "mail.google.com"). An IP address and a one-word name have none.
    /// </summary>
    public static bool Covers(string rule, string host) =>
        host == rule || (rule.Contains('.') && !IsIPv4(rule) && host.EndsWith("." + rule, StringComparison.Ordinal));

    /// <summary>The website's profile <paramref name="host"/> gets: the longest one that fits, the first of two alike; null for none.</summary>
    public static AppProfile? Matching(string? host, IEnumerable<AppProfile> profiles)
    {
        if (host is null) return null;
        AppProfile? found = null;
        var length = 0;
        foreach (var profile in profiles)
        {
            if (profile.Site is not { } rule || rule.Length <= length || !Covers(rule, host)) continue;
            found = profile;
            length = rule.Length;
        }
        return found;
    }

    /// <summary>
    /// The browsers whose address may be read, by the app's identifier as <see cref="AppProfile.MatchKey"/> gives it: Safari, Chrome,
    /// Edge, Brave, Arc, Vivaldi, Opera, Firefox and their early versions, on both platforms.
    /// </summary>
    private static readonly HashSet<string> Browsers =
    [
        "com.apple.safari", "com.apple.safaritechnologypreview",
        "com.google.chrome", "com.google.chrome.beta", "com.google.chrome.dev", "com.google.chrome.canary",
        "com.microsoft.edgemac", "com.microsoft.edgemac.beta", "com.microsoft.edgemac.dev", "com.microsoft.edgemac.canary",
        "com.brave.browser", "com.brave.browser.beta", "com.brave.browser.nightly",
        "company.thebrowser.browser",
        "com.vivaldi.vivaldi", "com.vivaldi.vivaldi.snapshot",
        "com.operasoftware.opera", "com.operasoftware.operanext", "com.operasoftware.operadeveloper", "com.operasoftware.operagx",
        "org.mozilla.firefox", "org.mozilla.firefoxdeveloperedition", "org.mozilla.nightly",
        "chrome", "msedge", "brave", "arc", "vivaldi", "opera", "firefox",
    ];

    /// <summary>Whether <paramref name="app"/> is a browser named here.</summary>
    public static bool IsBrowser(string? app) => app is not null && Browsers.Contains(AppProfile.MatchKey(app));

    /// <summary>
    /// Whether <paramref name="app"/>, the app in front as a recording starts, is asked for its page's address: only a
    /// known browser, and only while at least one website has settings. The one place that says so.
    /// </summary>
    public static bool Asks(string? app, IEnumerable<AppProfile> profiles) => IsBrowser(app) && profiles.Any(p => p.Site is not null);

    // MARK: Reading a host

    /// <summary>
    /// The scheme an address starts with, in lower case; null without one. "example.com:8080" has a port, not a scheme.
    /// </summary>
    private static string? Scheme(string text)
    {
        var colon = text.IndexOf(':');
        if (colon <= 0 || !char.IsAsciiLetter(text[0])) return null;
        var scheme = text[..colon];
        if (!scheme.All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.')) return null;
        var after = text[(colon + 1)..];
        var digits = after.TakeWhile(char.IsAsciiDigit).Count();
        if (digits > 0 && (digits == after.Length || after[digits] is '/' or '\\' or '?' or '#')) return null;
        return scheme.ToLowerInvariant();
    }

    /// <summary>A host in the form it's compared in; null when no host can be called that.</summary>
    private static string? Canonical(string text)
    {
        string host;
        try
        {
            host = text.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Normalize(NormalizationForm.FormC).Replace('\u3002', '.');
        }
        catch (ArgumentException)
        {
            return null;
        }
        if (host.EndsWith('.')) host = host[..^1];
        var labels = new List<string>();
        foreach (var label in host.Split('.'))
        {
            if (Label(label) is not { } ascii) return null;
            labels.Add(ascii);
        }
        host = string.Join('.', labels);
        if (host.Length > 253) return null;
        return labels[^1].All(char.IsAsciiDigit) && !IsIPv4(host) ? null : host;
    }

    /// <summary>One part of a host, an international one as "xn--…"; null when it can't be one.</summary>
    private static string? Label(string label)
    {
        if (label.Length == 0 || label[0] == '-' || label[^1] == '-') return null;
        var plain = true;
        foreach (var rune in label.EnumerateRunes())
        {
            if (rune.IsAscii)
            {
                if (!(char.IsAsciiLetterOrDigit((char)rune.Value) || rune.Value is '-' or '_')) return null;
                continue;
            }
            plain = false;
            if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.LowercaseLetter or UnicodeCategory.UppercaseLetter
                or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter
                or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.DecimalDigitNumber
                or UnicodeCategory.OtherSymbol)) return null;
        }
        var ascii = plain ? label : "xn--" + Encoded(label);
        return ascii.Length <= 63 ? ascii : null;
    }

    private static bool IsIPv4(string host)
    {
        var parts = host.Split('.');
        return parts.Length == 4 && parts.All(p => p.Length is >= 1 and <= 3 && p.All(char.IsAsciiDigit)
                                                   && (p.Length == 1 || p[0] != '0')
                                                   && int.Parse(p, CultureInfo.InvariantCulture) <= 255);
    }

    // MARK: Punycode (RFC 3492), written out so that both platforms give an international name the same letters

    private const int Base = 36, TMin = 1, TMax = 26, Skew = 38, Damp = 700, InitialBias = 72, InitialN = 128;

    private static int Adapt(int delta, int points, bool first)
    {
        delta = first ? delta / Damp : delta / 2;
        delta += delta / points;
        var k = 0;
        for (; delta > (Base - TMin) * TMax / 2; k += Base) delta /= Base - TMin;
        return k + (Base - TMin + 1) * delta / (delta + Skew);
    }

    private static int Threshold(int k, int bias) => Math.Clamp(k - bias, TMin, TMax);

    private static char Digit(int value) => (char)(value < 26 ? 'a' + value : '0' + value - 26);

    /// <summary>What follows "xn--" for a label with letters outside ASCII (at most a few hundred characters: no overflow).</summary>
    private static string Encoded(string label)
    {
        // A label longer than any host can hold is refused by its length, whatever it's encoded as.
        var points = label.EnumerateRunes().Select(r => r.Value).Take(64).ToList();
        var result = new StringBuilder();
        foreach (var point in points.Where(p => p < InitialN)) result.Append((char)point);
        int basic = result.Length, handled = basic, n = InitialN, delta = 0, bias = InitialBias;
        if (basic > 0) result.Append('-');
        while (handled < points.Count)
        {
            var next = points.Where(p => p >= n).Min();
            delta += (next - n) * (handled + 1);
            n = next;
            foreach (var point in points)
            {
                if (point < n) delta++;
                if (point != n) continue;
                var q = delta;
                for (var k = Base; ; k += Base)
                {
                    var t = Threshold(k, bias);
                    if (q < t) break;
                    result.Append(Digit(t + (q - t) % (Base - t)));
                    q = (q - t) / (Base - t);
                }
                result.Append(Digit(q));
                bias = Adapt(delta, handled + 1, handled == basic);
                delta = 0;
                handled++;
            }
            delta++;
            n++;
        }
        return result.ToString();
    }

    /// <summary>The label an "xn--" one stands for; null when it stands for none.</summary>
    private static string? Decoded(string text)
    {
        var points = new List<int>();
        var hyphen = text.LastIndexOf('-');
        if (hyphen > 0) points.AddRange(text[..hyphen].Select(c => (int)c));
        long n = InitialN, i = 0;
        int bias = InitialBias, at = hyphen > 0 ? hyphen + 1 : 0;
        while (at < text.Length)
        {
            var before = i;
            long weight = 1;
            for (var k = Base; ; k += Base)
            {
                if (at >= text.Length) return null;
                var c = text[at++];
                var digit = c is >= 'a' and <= 'z' ? c - 'a' : c is >= '0' and <= '9' ? c - '0' + 26 : -1;
                if (digit < 0) return null;
                i += digit * weight;
                if (i > int.MaxValue) return null;
                var t = Threshold(k, bias);
                if (digit < t) break;
                weight *= Base - t;
                if (weight > int.MaxValue) return null;
            }
            var count = points.Count + 1;
            bias = Adapt((int)(i - before), count, before == 0);
            n += i / count;
            i %= count;
            if (!Rune.IsValid((int)Math.Min(n, int.MaxValue))) return null;
            points.Insert((int)i, (int)n);
            i++;
        }
        return points.Count == 0 ? null : string.Concat(points.Select(p => new Rune(p).ToString()));
    }
}
