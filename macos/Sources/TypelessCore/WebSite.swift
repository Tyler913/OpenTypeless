import Foundation

/// A website with settings of its own (WO-209): an `AppProfile` whose app is "site:" and a host ("site:mail.google.com").
/// Neither a bundle ID nor an executable's name can hold a colon, so a version from before websites keeps such a profile
/// and never runs it. This is what turns an address into its host, what says which website's settings a host gets, and what
/// says when a browser is asked for its address at all: only while there is a website, and only a browser named here. The
/// same on Windows (`WebSite`); `testdata/website-cases.json` keeps the two the same.
public enum WebSite {
    /// What a website's `AppProfile.app` starts with; its host follows.
    public static let prefix = "site:"

    /// How long a browser has to give its address, from the start of the recording, in seconds. The start never waits for
    /// it: the recording runs on, with the browser's own settings, and an answer after this is dropped.
    public static let deadline: TimeInterval = 0.3

    /// Why a text names no website.
    public enum Problem: String, Error, Equatable, Sendable {
        /// Nothing was typed.
        case empty
        /// An address, but not a website's ("file:", "mailto:", "chrome:").
        case notWeb
        /// One word, which no website is called by ("gmail").
        case incomplete
        /// No host can be called that.
        case invalid
    }

    /// The host a typed or pasted address names, in the form it's kept and compared in (lower case, an international name as
    /// "xn--…"), without "www.", port, path and user; or why it names none.
    public static func parse(_ text: String) -> Result<String, Problem> {
        var rest = Array(text.trimmingCharacters(in: .whitespacesAndNewlines).unicodeScalars)
        if rest.isEmpty { return .failure(.empty) }
        var named = false
        if let scheme = leadingScheme(rest) {
            guard scheme == "http" || scheme == "https" else { return .failure(.notWeb) }
            rest = Array(rest.dropFirst(scheme.unicodeScalars.count + 1).drop { $0 == "/" || $0 == "\\" })
            named = true
        } else if rest.count >= 2, rest[0] == "/", rest[1] == "/" {
            rest.removeFirst(2)
            named = true
        }
        if let end = rest.firstIndex(where: { endsHost($0) }) { rest = Array(rest[..<end]) }
        if let at = rest.lastIndex(of: "@") { rest = Array(rest[(at + 1)...]) }
        if let colon = rest.firstIndex(of: ":") {
            // More than one is an IPv6 address, which has no name to give settings to.
            guard rest[(colon + 1)...].allSatisfy({ isDigit($0) }) else { return .failure(.invalid) }
            rest = Array(rest[..<colon])
        }
        guard var host = canonical(rest) else { return .failure(.invalid) }
        if host.hasPrefix("www."), host.dropFirst(4).contains(".") { host.removeFirst(4) }
        if !named, !host.contains("."), host != "localhost" { return .failure(.incomplete) }
        return .success(host)
    }

    /// The host of `address`, as `parse` gives it; nil for none.
    public static func host(of address: String?) -> String? {
        guard let address else { return nil }
        return try? parse(address).get()
    }

    /// A host as it's shown: an international name in its own letters.
    public static func shown(_ host: String) -> String {
        host.split(separator: ".", omittingEmptySubsequences: false).map { part -> String in
            let label = String(part)
            guard label.hasPrefix("xn--"), let text = decoded(String(label.dropFirst(4))),
                  canonical(Array(text.unicodeScalars)) == label else { return label }
            return text
        }
        .joined(separator: ".")
    }

    /// The host a profile's app names; nil for an app's profile.
    static func host(ofApp app: String) -> String? {
        let text = app.trimmingCharacters(in: .whitespacesAndNewlines)
        guard isSite(text) else { return nil }
        let named = String(text.dropFirst(prefix.count))
        return host(of: "http://" + named) == named ? named : nil
    }

    /// Whether a profile's app is a website's, even one no host can be read from.
    public static func isSite(_ app: String) -> Bool {
        app.trimmingCharacters(in: .whitespacesAndNewlines).lowercased().hasPrefix(prefix)
    }

    /// A website's new profile, for a host `parse` gave.
    public static func newProfile(host: String, id: String = UUID().uuidString) -> AppProfile {
        AppProfile(id: id, app: prefix + host, name: shown(host))
    }

    /// Whether settings for `rule` count for `host`: its own, and its subdomains' ("google.com" for "mail.google.com"). An IP
    /// address and a one-word name have none.
    static func covers(_ rule: String, host: String) -> Bool {
        host == rule || (rule.contains(".") && !isIPv4(rule) && host.hasSuffix("." + rule))
    }

    /// The website's profile `host` gets: the longest one that fits, the first of two alike; nil for none.
    public static func matching(_ host: String?, in profiles: [AppProfile]) -> AppProfile? {
        guard let host else { return nil }
        var found: AppProfile?
        var length = 0
        for profile in profiles {
            guard let rule = profile.site, rule.count > length, covers(rule, host: host) else { continue }
            found = profile
            length = rule.count
        }
        return found
    }

    /// The browsers whose address may be read, by the app's identifier as `AppProfile.matchKey` gives it: Safari, Chrome, Edge, Brave,
    /// Arc, Vivaldi, Opera, Firefox and their early versions, on both platforms.
    private static let browsers: Set<String> = [
        "com.apple.safari", "com.apple.safaritechnologypreview",
        "com.google.chrome", "com.google.chrome.beta", "com.google.chrome.dev", "com.google.chrome.canary",
        "com.microsoft.edgemac", "com.microsoft.edgemac.beta", "com.microsoft.edgemac.dev", "com.microsoft.edgemac.canary",
        "com.brave.browser", "com.brave.browser.beta", "com.brave.browser.nightly",
        "company.thebrowser.browser",
        "com.vivaldi.vivaldi", "com.vivaldi.vivaldi.snapshot",
        "com.operasoftware.opera", "com.operasoftware.operanext", "com.operasoftware.operadeveloper", "com.operasoftware.operagx",
        "org.mozilla.firefox", "org.mozilla.firefoxdeveloperedition", "org.mozilla.nightly",
        "chrome", "msedge", "brave", "arc", "vivaldi", "opera", "firefox",
    ]

    /// Whether `app` is a browser named here.
    static func isBrowser(_ app: String?) -> Bool {
        guard let app else { return false }
        return browsers.contains(AppProfile.matchKey(app))
    }

    /// Whether `app`, the app in front as a recording starts, is asked for its page's address: only a known browser, and only
    /// while at least one website has settings. The one place that says so.
    public static func asks(_ app: String?, profiles: [AppProfile]) -> Bool {
        isBrowser(app) && profiles.contains { $0.site != nil }
    }

    // MARK: Reading a host

    private static func isDigit(_ scalar: Unicode.Scalar) -> Bool { scalar.value >= 48 && scalar.value <= 57 }

    private static func isLetter(_ scalar: Unicode.Scalar) -> Bool {
        (scalar.value >= 97 && scalar.value <= 122) || (scalar.value >= 65 && scalar.value <= 90)
    }

    /// Whether an address's host ends at this character.
    private static func endsHost(_ scalar: Unicode.Scalar) -> Bool {
        scalar == "/" || scalar == "\\" || scalar == "?" || scalar == "#"
    }

    private static func string(_ scalars: [Unicode.Scalar]) -> String {
        var view = String.UnicodeScalarView()
        view.append(contentsOf: scalars)
        return String(view)
    }

    /// The scheme an address starts with, in lower case; nil without one. "example.com:8080" has a port, not a scheme.
    private static func leadingScheme(_ text: [Unicode.Scalar]) -> String? {
        guard let colon = text.firstIndex(of: ":"), colon > 0, isLetter(text[0]) else { return nil }
        let scheme = Array(text[..<colon])
        guard scheme.allSatisfy({ isLetter($0) || isDigit($0) || $0 == "+" || $0 == "-" || $0 == "." }) else { return nil }
        let after = Array(text[(colon + 1)...])
        let digits = after.prefix(while: { isDigit($0) }).count
        if digits > 0, digits == after.count || endsHost(after[digits]) { return nil }
        return string(scheme).lowercased()
    }

    /// A host in the form it's compared in; nil when no host can be called that.
    private static func canonical(_ text: [Unicode.Scalar]) -> String? {
        let mapped = string(text).precomposedStringWithCompatibilityMapping.lowercased().precomposedStringWithCanonicalMapping
        var scalars = mapped.unicodeScalars.map { (scalar: Unicode.Scalar) -> Unicode.Scalar in scalar == "\u{3002}" ? "." : scalar }
        if scalars.last == "." { scalars.removeLast() }
        var labels: [String] = []
        for part in scalars.split(separator: ".", omittingEmptySubsequences: false) {
            guard let ascii = label(Array(part)) else { return nil }
            labels.append(ascii)
        }
        let host = labels.joined(separator: ".")
        guard host.utf8.count <= 253, let last = labels.last else { return nil }
        if last.unicodeScalars.allSatisfy({ isDigit($0) }), !isIPv4(host) { return nil }
        return host
    }

    /// One part of a host, an international one as "xn--…"; nil when it can't be one.
    private static func label(_ scalars: [Unicode.Scalar]) -> String? {
        guard let first = scalars.first, let last = scalars.last, first != "-", last != "-" else { return nil }
        var plain = true
        for scalar in scalars {
            if scalar.isASCII {
                guard isLetter(scalar) || isDigit(scalar) || scalar == "-" || scalar == "_" else { return nil }
                continue
            }
            plain = false
            switch scalar.properties.generalCategory {
            case .lowercaseLetter, .uppercaseLetter, .titlecaseLetter, .modifierLetter, .otherLetter, .nonspacingMark, .spacingMark,
                 .decimalNumber, .otherSymbol: break
            default: return nil
            }
        }
        let ascii = plain ? string(scalars) : "xn--" + encoded(scalars)
        return ascii.utf8.count <= 63 ? ascii : nil
    }

    private static func isIPv4(_ host: String) -> Bool {
        let parts = host.split(separator: ".", omittingEmptySubsequences: false)
        return parts.count == 4 && parts.allSatisfy { part in
            guard (1...3).contains(part.utf8.count), part.unicodeScalars.allSatisfy({ isDigit($0) }), let number = Int(part) else { return false }
            return number <= 255 && (part.utf8.count == 1 || part.first != "0")
        }
    }

    // MARK: Punycode (RFC 3492), written out so that both platforms give an international name the same letters

    private static let base = 36, tMin = 1, tMax = 26, skew = 38, damp = 700, initialBias = 72, initialN = 128

    private static func adapt(_ change: Int, points: Int, first: Bool) -> Int {
        var delta = first ? change / damp : change / 2
        delta += delta / points
        var k = 0
        while delta > (base - tMin) * tMax / 2 {
            delta /= base - tMin
            k += base
        }
        return k + (base - tMin + 1) * delta / (delta + skew)
    }

    private static func threshold(_ k: Int, bias: Int) -> Int { min(max(k - bias, tMin), tMax) }

    private static func digit(_ value: Int) -> Unicode.Scalar {
        Unicode.Scalar(UInt8(value < 26 ? 97 + value : 48 + value - 26))
    }

    /// What follows "xn--" for a label with letters outside ASCII.
    private static func encoded(_ label: [Unicode.Scalar]) -> String {
        // A label longer than any host can hold is refused by its length, whatever it's encoded as.
        let points = label.prefix(64).map { Int($0.value) }
        var result = label.prefix(64).filter { $0.isASCII }
        let basic = result.count
        var handled = basic, n = initialN, delta = 0, bias = initialBias
        if basic > 0 { result.append("-") }
        while handled < points.count {
            guard let next = points.filter({ $0 >= n }).min() else { break }
            delta += (next - n) * (handled + 1)
            n = next
            for point in points {
                if point < n { delta += 1 }
                guard point == n else { continue }
                var q = delta
                var k = base
                while true {
                    let t = threshold(k, bias: bias)
                    if q < t { break }
                    result.append(digit(t + (q - t) % (base - t)))
                    q = (q - t) / (base - t)
                    k += base
                }
                result.append(digit(q))
                bias = adapt(delta, points: handled + 1, first: handled == basic)
                delta = 0
                handled += 1
            }
            delta += 1
            n += 1
        }
        return string(result)
    }

    /// The label an "xn--" one stands for; nil when it stands for none.
    private static func decoded(_ text: String) -> String? {
        let scalars = Array(text.unicodeScalars)
        var points: [Unicode.Scalar] = []
        var at = 0
        if let hyphen = scalars.lastIndex(of: "-"), hyphen > 0 {
            points = Array(scalars[..<hyphen])
            at = hyphen + 1
        }
        var n = initialN, i = 0, bias = initialBias
        while at < scalars.count {
            let before = i
            var weight = 1
            var k = base
            while true {
                guard at < scalars.count else { return nil }
                let scalar = scalars[at]
                at += 1
                let value: Int
                if scalar.value >= 97, scalar.value <= 122 {
                    value = Int(scalar.value) - 97
                } else if isDigit(scalar) {
                    value = Int(scalar.value) - 48 + 26
                } else {
                    return nil
                }
                i += value * weight
                guard i <= Int(Int32.max) else { return nil }
                let t = threshold(k, bias: bias)
                if value < t { break }
                weight *= base - t
                guard weight <= Int(Int32.max) else { return nil }
                k += base
            }
            let count = points.count + 1
            bias = adapt(i - before, points: count, first: before == 0)
            n += i / count
            i %= count
            guard n <= 0x10FFFF, let point = Unicode.Scalar(UInt32(n)) else { return nil }
            points.insert(point, at: i)
            i += 1
        }
        return points.isEmpty ? nil : string(points)
    }
}
