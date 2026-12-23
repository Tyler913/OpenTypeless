import Foundation

/// Where a mode of the speaker's own runs (WO-170): the apps whose profile names it (`AppProfile.modeID`), as the mode's
/// editor shows and changes them. It reads and changes the profiles as they are: which app names which mode is stored in
/// the profile alone. The same as Windows' `ModeApps`, checked by `testdata/mode-apps-cases.json`.
public enum ModeApps {
    /// The most apps the editor shows as chips; the rest are "and 2 more ›".
    public static let shownLimit = 6
    /// The most apps a mode's row names ("In Mail, Outlook and 2 more").
    public static let namedLimit = 2

    /// An app that runs the mode.
    public struct App: Equatable, Identifiable, Sendable {
        /// The profile's ID.
        public let id: String
        /// The app's name as its profile names it, its identifier when the name is blank.
        public let name: String
    }

    /// An app that has a profile and doesn't run the mode, as "Add app" offers it.
    public struct Candidate: Equatable, Identifiable, Sendable {
        public let id: String
        public let name: String
        /// The other mode the profile names now, on or off; nil for the clean-up (or a mode that's gone).
        public let now: String?
    }

    /// The first apps of a list, and how many more there are.
    public struct Shown: Equatable, Sendable {
        public let apps: [App]
        public let more: Int
    }

    /// The apps whose profile names the mode `id`, in the Apps page's order.
    public static func apps(of id: String, in profiles: [AppProfile]) -> [App] {
        profiles.filter { $0.modeID == id }.compactMap { profile in
            self.name(of: profile).map { App(id: profile.id, name: $0) }
        }
    }

    /// The first `limit` of `apps`, and how many more there are.
    public static func shown(_ apps: [App], limit: Int) -> Shown {
        Shown(apps: Array(apps.prefix(limit)), more: max(0, apps.count - limit))
    }

    /// The other apps that have a profile, in the Apps page's order, each with the mode it runs now.
    public static func candidates(for id: String, in profiles: [AppProfile], modes: [CustomMode]) -> [Candidate] {
        profiles.filter { $0.modeID != id }.compactMap { profile in
            guard let shown = self.name(of: profile) else { return nil }
            let now = profile.modeID.flatMap { other in modes.first { $0.id == other }?.name }
            return Candidate(id: profile.id, name: shown, now: now)
        }
    }

    /// The profile `profileID` running the mode `id` instead of what it runs now; nil when it's gone or runs it already.
    public static func adding(_ id: String, to profileID: String, in profiles: [AppProfile]) -> AppProfile? {
        guard var profile = profiles.first(where: { $0.id == profileID }), profile.modeID != id else { return nil }
        profile.modeID = id
        return profile
    }

    /// The profile `profileID` back on the clean-up, the rest of it as it is; nil when it's gone or doesn't run `id`.
    public static func removing(_ id: String, from profileID: String, in profiles: [AppProfile]) -> AppProfile? {
        guard var profile = profiles.first(where: { $0.id == profileID }), profile.modeID == id else { return nil }
        profile.modeID = nil
        return profile
    }

    /// The app's name as its profile names it, its identifier when that's blank; nil when both are.
    private static func name(of profile: AppProfile) -> String? {
        let named = [profile.name, profile.app].map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
        return named.first { !$0.isEmpty }
    }
}
