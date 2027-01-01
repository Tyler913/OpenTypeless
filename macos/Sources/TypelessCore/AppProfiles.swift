import Foundation

/// Settings for one app, or for one website (WO-209, see `WebSite`). When a dictation starts with that app in front, or in a
/// browser on that website, its overrides apply to the whole dictation: the speech-to-text language, whether and how it's
/// cleaned up, and whether Return is pressed after the paste. What a profile leaves unset follows the global settings. Like
/// VoiceInk's modes and Superwhisper's auto-switching. Nothing about the app or the website (its name, its window title, its
/// address) goes to the model; only the instructions the user wrote do.
public struct AppProfile: Codable, Equatable, Identifiable, Sendable {
    public var id: String
    /// The app it's for: a bundle ID on macOS ("com.tinyspeck.slackmacgap"), an executable name on Windows ("slack.exe").
    /// Compared as `matchKey` does. A website's is "site:" and its host ("site:mail.google.com"), which no app is called.
    public var app: String
    /// The app's name, shown in Settings and History; a website's is its host, shown in Settings only.
    public var name: String
    /// Clean-up preferences for this app, added after the global ones; "" adds none.
    public var instructions: String
    /// How heavily the text is cleaned up, `.off` for not at all; nil follows the recommended settings for the app, if
    /// any, else the global setting (see `DictationSettings.applying`).
    public var strength: PolishStrength?
    /// Press Return (Enter on Windows) after the paste; nil follows the global setting.
    public var pressEnter: Bool?
    /// Spoken-language hint for speech-to-text, "" to auto-detect; nil follows the global setting.
    public var language: String?
    /// How much structure the cleaned-up text gets; nil follows the app's built-in layout (see `TextLayout.builtIn`).
    public var layout: TextLayout?
    /// The speaker's own mode the dictation key runs in this app (WO-135): a `CustomMode`'s `id`. nil runs the clean-up,
    /// as before. One that's gone or off runs the clean-up too (see `modeChoice`), so deleting a mode never breaks the app.
    public var modeID: String?

    public init(id: String = UUID().uuidString, app: String, name: String, instructions: String = "",
                strength: PolishStrength? = nil, pressEnter: Bool? = nil, language: String? = nil, layout: TextLayout? = nil,
                modeID: String? = nil) {
        self.id = id
        self.app = app
        self.name = name
        self.instructions = instructions
        self.strength = strength
        self.pressEnter = pressEnter
        self.language = language
        self.layout = layout
        self.modeID = modeID
    }

    enum CodingKeys: String, CodingKey {
        case id, app, name, instructions, polish, strength, pressEnter, language, layout, modeID
    }

    /// The host this is for ("mail.google.com"); nil for an app's profile.
    public var site: String? { WebSite.host(ofApp: app) }

    /// Lenient, so a profile saved by another version still loads: a field that's missing or of the wrong type counts
    /// as unset rather than losing every profile. A missing ID is left empty for `withUniqueIDs` to fill in once.
    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        id = ((try? c.decodeIfPresent(String.self, forKey: .id)) ?? nil) ?? ""
        app = ((try? c.decodeIfPresent(String.self, forKey: .app)) ?? nil) ?? ""
        name = ((try? c.decodeIfPresent(String.self, forKey: .name)) ?? nil) ?? app
        instructions = ((try? c.decodeIfPresent(String.self, forKey: .instructions)) ?? nil) ?? ""
        // Saved by an older version as on or off, which `strength` refines (see `PolishStrength.stored`).
        strength = PolishStrength.stored(enabled: (try? c.decodeIfPresent(Bool.self, forKey: .polish)) ?? nil,
                                         level: (try? c.decodeIfPresent(String.self, forKey: .strength)) ?? nil)
        pressEnter = (try? c.decodeIfPresent(Bool.self, forKey: .pressEnter)) ?? nil
        language = (try? c.decodeIfPresent(String.self, forKey: .language)) ?? nil
        // One this version doesn't know counts as unset too.
        layout = ((try? c.decodeIfPresent(String.self, forKey: .layout)) ?? nil).flatMap(TextLayout.init(rawValue:))
        // Saved before modes went by app: none. An empty one counts as none too.
        modeID = Self.storedModeID((try? c.decodeIfPresent(String.self, forKey: .modeID)) ?? nil)
    }

    /// A saved mode ID as it's kept: nil when it's missing or blank.
    static func storedModeID(_ id: String?) -> String? {
        guard let id, !id.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return nil }
        return id
    }

    /// Unset overrides aren't written. The strength goes with the on/off switch older versions read, so they still clean
    /// up, or don't, as it says.
    public func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(id, forKey: .id)
        try c.encode(app, forKey: .app)
        try c.encode(name, forKey: .name)
        try c.encode(instructions, forKey: .instructions)
        if let strength {
            try c.encode(strength != .off, forKey: .polish)
            try c.encode(strength.rawValue, forKey: .strength)
        }
        try c.encodeIfPresent(pressEnter, forKey: .pressEnter)
        try c.encodeIfPresent(language, forKey: .language)
        try c.encodeIfPresent(layout, forKey: .layout)
        try c.encodeIfPresent(modeID, forKey: .modeID)
    }

    /// How app identifiers compare: case-insensitively (bundle IDs are, and so are Windows file names), ignoring the
    /// whitespace around them and a trailing ".exe", so "Slack.exe", "slack.EXE" and "slack" are the same app.
    public static func matchKey(_ app: String) -> String {
        var key = app.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if key.hasSuffix(".exe") { key.removeLast(4) }
        return key
    }

    /// Whether this profile is for `app`. A profile with no app matches nothing.
    public func matches(_ app: String?) -> Bool {
        guard let app else { return false }
        let key = Self.matchKey(self.app)
        return !key.isEmpty && key == Self.matchKey(app)
    }

    /// The profile for `app`: the first one that matches, nil when none does or the app isn't known.
    public static func matching(_ app: String?, in profiles: [AppProfile]) -> AppProfile? {
        profiles.first { $0.matches(app) }
    }

    /// Whether every setting follows the global one.
    public var isEmpty: Bool {
        strength == nil && pressEnter == nil && language == nil && layout == nil && modeID == nil
            && instructions.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    /// What the dictation key runs in this app (WO-135), given the speaker's `modes` now.
    public enum ModeChoice: Equatable, Sendable {
        /// No mode chosen: the clean-up.
        case cleanUp
        /// The mode, which is on: it runs.
        case mode(CustomMode)
        /// The mode is there but off: the clean-up runs until it's on again.
        case off(CustomMode)
        /// The mode was deleted: the clean-up runs, and the summary says so.
        case deleted

        /// The mode that runs; nil when the clean-up does.
        public var runs: CustomMode? {
            if case let .mode(mode) = self { return mode }
            return nil
        }

        /// Its name in the shared cases: "cleanUp", "mode", "off" or "deleted".
        public var caseName: String {
            switch self {
            case .cleanUp: return "cleanUp"
            case .mode: return "mode"
            case .off: return "off"
            case .deleted: return "deleted"
            }
        }
    }

    /// What the dictation key runs in this app: its mode while it's there and on, else the clean-up.
    public func modeChoice(in modes: [CustomMode]) -> ModeChoice {
        Self.modeChoice(modeID, in: modes)
    }

    /// What a profile naming the mode `id` runs, given `modes`.
    public static func modeChoice(_ id: String?, in modes: [CustomMode]) -> ModeChoice {
        guard let id = storedModeID(id) else { return .cleanUp }
        guard let mode = modes.first(where: { $0.id == id }) else { return .deleted }
        return mode.isOn ? .mode(mode) : .off(mode)
    }

    /// What the menu-bar panel says the app in front runs (WO-154): "In Mail: Email reply". The app's name as its profile
    /// names it (its identifier when the name is blank), and the mode that runs there.
    public struct FrontModeLine: Equatable, Sendable {
        public let appName: String
        public let mode: CustomMode
    }

    /// The line for `app`, the app in front: its profile's mode while it's there and on (`modeChoice`); nil with no app,
    /// no profile for it, or a profile whose mode doesn't run (none, off or deleted), so the panel shows no empty line.
    public static func frontMode(profiles: [AppProfile], modes: [CustomMode], app: String?) -> FrontModeLine? {
        guard let profile = matching(app, in: profiles), let mode = profile.modeChoice(in: modes).runs else { return nil }
        let name = profile.name.trimmingCharacters(in: .whitespacesAndNewlines)
        return FrontModeLine(appName: name.isEmpty ? profile.app.trimmingCharacters(in: .whitespacesAndNewlines) : name,
                             mode: mode)
    }

    /// A saved list. Whatever in it isn't a profile is skipped rather than losing the others (and having the next edit
    /// save over them); nil when it isn't a list at all.
    public static func list(from data: Data) -> [AppProfile]? {
        (try? JSONDecoder().decode([Lenient].self, from: data))?.compactMap(\.profile)
    }

    /// One entry of a saved list: a profile, or nothing when it isn't one.
    private struct Lenient: Decodable {
        let profile: AppProfile?
        init(from decoder: Decoder) throws { profile = try? AppProfile(from: decoder) }
    }

    /// The profiles with an ID each can be found by again (by an edit, Remove, or a retry from History): one saved
    /// without an ID, or with another's, gets a new one. Done once when they're loaded, and saved, so the IDs stay put.
    public static func withUniqueIDs(_ profiles: [AppProfile]) -> [AppProfile] {
        var seen = Set<String>()
        return profiles.map { profile in
            var profile = profile
            if profile.id.trimmingCharacters(in: .whitespaces).isEmpty || seen.contains(profile.id) { profile.id = UUID().uuidString }
            seen.insert(profile.id)
            return profile
        }
    }
}

/// What one dictation runs with: the global settings, with the overrides of the profile for the app it was spoken in.
/// Taken once, when the recording starts, and used for everything that dictation does (its speech-to-text, a clean-up
/// started ahead of time, the backup model, the Return after the paste, a retry from History), so another app coming to
/// the front before the key is released doesn't change what the text was spoken for.
public struct DictationSettings: Equatable, Sendable {
    public var polishEnabled: Bool
    public var pressEnter: Bool
    /// Spoken-language hint for speech-to-text; "" auto-detects.
    public var language: String
    /// The clean-up preferences: the global ones, then the app's.
    public var extraInstructions: String
    /// The profile applied; nil when none was (the global settings as they are).
    public var profileID: String?
    public var profileName: String?
    /// How much structure the cleaned-up text gets (see `TextLayout`).
    public var layout: TextLayout = .natural
    /// How heavily the text is cleaned up while `polishEnabled`: never `.off`, which `polishEnabled` says.
    public var strength: PolishStrength = .standard
    /// The kind of app whose recommended strength applied (see `RecommendedApps`); nil when none did.
    public var recommendation: AppCategory?
    /// The custom mode the profile applied names (WO-135, `AppProfile.modeID`), whether or not it's still there and on:
    /// `customMode(in:)` says what runs. nil without one.
    public var modeID: String?
    /// The profile's own preferences alone (`AppProfile.instructions`, trimmed; "" without), which a mode gets as data
    /// (WO-141, `PolishOptions.customAppPreferences`): the clean-up gets them in `extraInstructions`, after the global ones.
    public var appPreferences: String = ""
    /// The browser a website's settings were taken in (WO-209), as `AppProfile.matchKey` gives it; nil for an app's settings or
    /// none. It stands in for `profileID` and `profileName`, which a website's settings leave nil: those go into the log and
    /// into History, and which website it was never does.
    public var siteBrowser: String?

    public init(polishEnabled: Bool, pressEnter: Bool, language: String, extraInstructions: String) {
        self.polishEnabled = polishEnabled
        self.pressEnter = pressEnter
        self.language = language
        self.extraInstructions = extraInstructions
    }

    /// The clean-up as it runs at `strength`: on at that strength, or off.
    public func withStrength(_ strength: PolishStrength) -> DictationSettings {
        var settings = self
        settings.polishEnabled = strength != .off
        if strength != .off { settings.strength = strength }
        return settings
    }

    /// How heavily the text is cleaned up: `strength`, or `.off`.
    public var effectiveStrength: PolishStrength { polishEnabled ? strength : .off }

    /// These settings with `profile`'s overrides on top; unchanged without one. The layout is the profile's, else the
    /// built-in one of the app (`app`, or the profile's own), else as it was. `recommendation`: the kind of app it is,
    /// when the recommended settings are on (see `RecommendedApps`), whose strength applies unless the profile sets one;
    /// it only picks how heavily, never whether, so with clean-up off it changes nothing. A website's profile isn't named in
    /// the result (`siteBrowser`).
    public func applying(_ profile: AppProfile?, app: String? = nil, recommendation: AppCategory? = nil) -> DictationSettings {
        var settings = self
        settings.layout = profile?.layout ?? TextLayout.builtIn(for: app ?? profile?.app) ?? layout
        if let recommendation, polishEnabled, profile?.strength == nil {
            settings.strength = recommendation.strength
            settings.recommendation = recommendation
        }
        guard let profile else { return settings }
        if let strength = profile.strength { settings = settings.withStrength(strength) }
        settings.pressEnter = profile.pressEnter ?? pressEnter
        settings.language = profile.language ?? language
        settings.extraInstructions = Self.combine(extraInstructions, profile.instructions)
        let isSite = WebSite.isSite(profile.app)
        settings.profileID = isSite ? nil : profile.id
        settings.profileName = isSite ? nil : profile.name
        settings.siteBrowser = isSite ? AppProfile.matchKey(app ?? "") : nil
        settings.modeID = profile.modeID
        settings.appPreferences = profile.instructions.trimmingCharacters(in: .whitespacesAndNewlines)
        return settings
    }

    /// The custom mode the dictation key runs with these settings (WO-135): the profile's, while it's there and on; nil
    /// runs the clean-up.
    public func customMode(in modes: [CustomMode]) -> CustomMode? {
        AppProfile.modeChoice(modeID, in: modes).runs
    }

    /// Whether these are the settings `app` (the one in front when the key is released, or when the text goes in) gets:
    /// it has the same profile as the app the dictation was started in, or, like that one, none. Otherwise the text goes
    /// to the clipboard, and Return isn't pressed: one app's profile never sends the text in another (a terminal, say),
    /// and an app's own profile isn't skipped. Without profiles on either side, the text goes where it always has. A
    /// website's settings suit the browser they were taken in and no other app: the address isn't read a second time, so
    /// another tab of that browser isn't noticed.
    public func suit(_ app: String?, in profiles: [AppProfile]) -> Bool {
        if let siteBrowser { return app.map { AppProfile.matchKey($0) } == siteBrowser }
        return AppProfile.matching(app, in: profiles)?.id == profileID
    }

    /// Whether transcripts saved with a recording can stand in for this run's: only when it's cut into the same chunks
    /// (`Chunker.layout`) and transcribed with the same language hint, which a profile or the global setting may have
    /// changed since. A record from before the hint was saved (nil) is taken to have auto-detected, the default, so only
    /// a run that auto-detects reuses its transcripts; any other sends its chunks again.
    public func reusesTranscripts(layout: Int?, language savedLanguage: String?) -> Bool {
        layout == Chunker.layout && (savedLanguage ?? "") == language
    }

    /// The global preferences, then the app's on a line of their own; the prompt shows both as the speaker's own
    /// preferences, after the tuned instructions, never in their place.
    static func combine(_ global: String, _ app: String) -> String {
        [global, app].map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty }
            .joined(separator: "\n")
    }
}

/// What an app's row on the Apps page names under its name (WO-141), shared so both apps name the same things: each app
/// words the parts itself. Under a mode that runs, what runs: the mode, Return, the spoken language and the app's own
/// preferences, which go with the mode; the strength and the layout are left out, since they only apply when the mode
/// can't run. With no mode, a deleted one or one that's off, the clean-up's settings as before (WO-135).
public enum AppProfileSummary {
    public enum Part: Equatable, Sendable {
        /// The mode that runs.
        case mode(CustomMode)
        /// The mode chosen, but off: the clean-up runs.
        case modeOff(CustomMode)
        /// The mode chosen was deleted: the clean-up runs.
        case modeDeleted
        case strength(PolishStrength)
        case pressEnter(Bool)
        case language(String)
        case layout(TextLayout)
        /// The app's own clean-up preferences (no mode runs).
        case cleanUpPreferences
        /// The app's own preferences, which go with the mode that runs (and with the clean-up when it can't).
        case preferences

        /// Its name in the shared cases.
        public var key: String {
            switch self {
            case .mode: return "mode"
            case .modeOff: return "modeOff"
            case .modeDeleted: return "modeDeleted"
            case .strength: return "strength"
            case .pressEnter: return "pressEnter"
            case .language: return "language"
            case .layout: return "layout"
            case .cleanUpPreferences: return "cleanUpPreferences"
            case .preferences: return "preferences"
            }
        }
    }

    /// The parts of `profile`'s summary, in order, given the speaker's `modes` now; empty when it follows the usual
    /// settings in everything.
    public static func parts(_ profile: AppProfile, modes: [CustomMode]) -> [Part] {
        let choice = profile.modeChoice(in: modes)
        let hasPreferences = !profile.instructions.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        var parts: [Part] = []
        if case let .mode(mode) = choice {
            parts.append(.mode(mode))
            if let enter = profile.pressEnter { parts.append(.pressEnter(enter)) }
            if let language = profile.language { parts.append(.language(language)) }
            if hasPreferences { parts.append(.preferences) }
            return parts
        }
        switch choice {
        case let .off(mode): parts.append(.modeOff(mode))
        case .deleted: parts.append(.modeDeleted)
        case .cleanUp, .mode: break
        }
        if let strength = profile.strength { parts.append(.strength(strength)) }
        if let enter = profile.pressEnter { parts.append(.pressEnter(enter)) }
        if let language = profile.language { parts.append(.language(language)) }
        if let layout = profile.layout { parts.append(.layout(layout)) }
        if hasPreferences { parts.append(.cleanUpPreferences) }
        return parts
    }

    /// "Clean-up and layout ›" (WO-173): the line an open app's strength and layout are folded under. What it says while
    /// it's closed, and whether it starts open.
    public struct CleanUpLine: Equatable, Sendable {
        /// The mode that runs here: the strength and the layout are only for when it can't ("If “Email reply” can't run:
        /// Standard"). nil when the clean-up runs.
        public let mode: CustomMode?
        /// The strength the app gets: its own, else the usual one for it.
        public let strength: PolishStrength
        /// The layout the app was given. nil: its own by default ("as the app does").
        public let layout: TextLayout?
        /// Whether the line names the layout: not while clean-up is off, which uses none, nor under a mode that runs
        /// unless the app was given one.
        public let namesLayout: Bool
        /// Open from the start when one of its rows differs from the default and no mode runs, so a choice is never
        /// hidden.
        public let startsOpen: Bool
    }

    /// The line for `profile`, given the speaker's `modes` and the strength the app gets without one of its own.
    public static func cleanUpLine(_ profile: AppProfile, modes: [CustomMode], defaultStrength: PolishStrength) -> CleanUpLine {
        let mode = profile.modeChoice(in: modes).runs
        let strength = profile.strength ?? defaultStrength
        return CleanUpLine(mode: mode, strength: strength, layout: profile.layout,
                           namesLayout: strength != .off && (mode == nil || profile.layout != nil),
                           startsOpen: mode == nil && (profile.strength != nil || profile.layout != nil))
    }
}


/// The speaker's own modes that the menu-bar panel can list (WO-154): those that are on, in the speaker's own order, which is
/// the array's (WO-188; it was their keys' slots' before), and at most `CustomModes.limit`.
public enum PanelModeList {
    /// `slots` no longer decides anything: a mode's key slot is where its key is kept, not its place in the list.
    public static func rows(modes: [CustomMode], slots _: [Int: String] = [:]) -> [CustomMode] {
        Array(modes.filter(\.isOn).prefix(CustomModes.limit))
    }

    /// The most modes the panel lists (WO-193), the first of the speaker's order (WO-188), on every screen: it's for a
    /// quick look and a quick switch, and stays short enough that nothing in it is out of sight.
    public static let most = 3

    /// The ones of `rows` that the panel shows: the first `most`. The mode that runs in the app in front (`front`, its ID) is
    /// always one of them, in the last one's place when it comes later, so the panel never has to say in words what runs
    /// here. The others are behind "All modes ›".
    public static func shown(_ rows: [CustomMode], front: String?) -> [CustomMode] {
        var shown = Array(rows.prefix(most))
        if let front, let later = rows.dropFirst(most).first(where: { $0.id == front }) { shown[shown.count - 1] = later }
        return shown
    }
}
