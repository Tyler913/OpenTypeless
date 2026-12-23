import Foundation
import Testing
@testable import TypelessCore

/// Settings for a website (WO-209), against the cases the Windows tests read too.
@Suite struct WebSiteTests {
    static func cases() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/website-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    private func site(_ host: String, id: String = "S") -> AppProfile {
        AppProfile(id: id, app: WebSite.prefix + host, name: host)
    }

    private func global(language: String = "", instructions: String = "") -> DictationSettings {
        DictationSettings(polishEnabled: true, pressEnter: false, language: language, extraInstructions: instructions)
    }

    @Test func hostsMatchSharedCases() throws {
        for item in try Self.cases()["hosts"] as! [[String: Any]] {
            let text = item["text"] as! String
            switch WebSite.parse(text) {
            case let .success(host):
                #expect(host == item["host"] as? String, "\(text)")
                #expect(WebSite.shown(host) == item["shown"] as? String ?? host, "\(text)")
                // What's kept reads as itself again, so a saved website is always found.
                #expect(WebSite.newProfile(host: host).site == host, "\(text)")
                #expect(WebSite.newProfile(host: host).name == WebSite.shown(host), "\(text)")
            case let .failure(problem):
                #expect(problem.rawValue == item["problem"] as? String, "\(text)")
            }
        }
    }

    @Test func rulesMatchSharedCases() throws {
        for item in try Self.cases()["rules"] as! [[String: Any]] {
            let profiles = (item["sites"] as! [String]).enumerated().map { site($0.element, id: "\($0.offset)") }
            let expected = (item["expected"] as? Int).map(String.init)
            #expect(WebSite.matching(item["host"] as? String, in: profiles)?.id == expected, "\(item)")
        }
    }

    @Test func onlyAKnownBrowserIsAskedAndOnlyWhileAWebsiteHasSettings() throws {
        for item in try Self.cases()["asks"] as! [[String: Any]] {
            let profiles = (item["apps"] as! [String]).map { AppProfile(app: $0, name: "A") }
            #expect(WebSite.asks(item["app"] as? String, profiles: profiles) == item["expected"] as! Bool, "\(item)")
        }
    }

    @Test func aWebsitesSettingsNeverSayWhichWebsite() {
        let profile = AppProfile(id: "SITE-1", app: "site:mail.example.com", name: "mail.example.com", instructions: " Formal. ",
                                 strength: .light, pressEnter: true, language: "de", modeID: "M")
        let settings = global(language: "en", instructions: "Short.").applying(profile, app: "com.google.Chrome")
        #expect(settings.profileID == nil)
        #expect(settings.profileName == nil)
        #expect(!"\(settings)".contains("example"))
        #expect(!"\(settings)".contains("SITE-1"))
        #expect(settings.siteBrowser == "com.google.chrome")
        #expect(settings.pressEnter)
        #expect(settings.language == "de")
        #expect(settings.strength == .light)
        #expect(settings.extraInstructions == "Short.\nFormal.")
        #expect(settings.appPreferences == "Formal.")
        #expect(settings.modeID == "M")
    }

    @Test func aWebsitesSettingsSuitItsBrowserOnly() {
        let profiles = [site("mail.google.com"), AppProfile(id: "C", app: "com.google.Chrome", name: "Chrome")]
        let settings = global().applying(profiles[0], app: "com.google.Chrome")
        #expect(settings.suit("com.google.chrome", in: profiles))
        #expect(!settings.suit("com.microsoft.edgemac", in: profiles))
        #expect(!settings.suit("com.apple.TextEdit", in: profiles))
        #expect(!settings.suit(nil, in: profiles))
        // The other way round goes by the apps, as it always has: the browser's own settings are what's known of it.
        #expect(global().applying(profiles[1], app: "com.google.Chrome").suit("com.google.Chrome", in: profiles))
        #expect(!global().suit("com.google.Chrome", in: profiles))
        #expect(global().suit("com.microsoft.edgemac", in: profiles))
    }

    @Test func aWebsiteIsNoApp() throws {
        // What a version from before websites does with one: it looks for the app in front, and finds none by this name.
        let profiles = [site("chrome", id: "1"), site("mail.google.com", id: "2")]
        for app in ["chrome.exe", "chrome", "mail.google.com", "com.apple.mail", "com.google.Chrome"] {
            #expect(AppProfile.matching(app, in: profiles) == nil, "\(app)")
        }
        #expect(AppProfile(app: "com.apple.mail", name: "Mail").site == nil)
        #expect(AppProfile(app: "", name: "").site == nil)
        // And it keeps the entry as it is.
        let saved = try JSONEncoder().encode(profiles)
        #expect(AppProfile.list(from: saved) == profiles)
    }

    @Test func aWebsitesModeRunsWhileItIsThereAndOn() {
        let mode = CustomMode(id: "M", name: "Email reply", instruction: "Write a reply.")
        var profile = site("mail.google.com")
        profile.modeID = "M"
        let settings = global().applying(profile, app: "com.google.Chrome")
        #expect(settings.customMode(in: [mode]) == mode)
        var off = mode
        off.isOn = false
        #expect(settings.customMode(in: [off]) == nil)
        #expect(settings.customMode(in: []) == nil)
        #expect(AppProfile.modeChoice(settings.modeID, in: []) == .deleted)
    }

    @Test func whatASyncBringsKeepsEachPlaceAndID() throws {
        let slack = AppProfile(id: "1", app: "com.tinyspeck.slackmacgap", name: "Slack")
        let mail = site("mail.google.com", id: "2")
        let word = AppProfile(id: "3", app: "com.microsoft.Word", name: "Word")
        let git = site("github.com", id: "4")
        let current = [slack, mail, word, git]
        let held = SyncFolder.profileItems(current, platform: "macOS")
        let sites = try #require(held["sites"])
        #expect(held["profiles"]?.map(\.key) == ["slack", "word"])
        #expect(sites.map(\.key) == ["mail.google.com", "github.com"])
        #expect(sites[0].value["macApp"] == nil)

        // The same things back: nothing moved.
        #expect(SyncFolder.mergedProfiles(current, apps: held["profiles"], sites: sites, platform: "macOS") == current)
        // One website changed, one gone, a new one last; the apps, which didn't change, stay.
        var changed = mail
        changed.pressEnter = true
        let merged = SyncFolder.mergedProfiles(current, apps: nil, sites: [
            SyncFolder.Item(key: "mail.google.com", value: SyncFolder.siteValue(changed)),
            SyncFolder.Item(key: "xn--mnchen-3ya.de", value: .object(["site": .string("xn--mnchen-3ya.de")])),
        ], platform: "macOS")
        try #require(merged.count == 4)
        #expect(Array(merged.prefix(3)) == [slack, changed, word])
        #expect(merged[3].app == "site:xn--mnchen-3ya.de")
        #expect(merged[3].name == "münchen.de")
        // And the apps' change leaves the websites.
        #expect(SyncFolder.mergedProfiles(current, apps: [], sites: nil, platform: "macOS") == [mail, git])
    }

    @Test func aWebsiteComesBackWhole() {
        let profile = AppProfile(id: "1", app: "site:mail.google.com", name: "mail.google.com", instructions: "Formal.",
                                 strength: .polished, pressEnter: false, language: "de", layout: .natural, modeID: "M")
        #expect(SyncFolder.siteProfile(from: SyncFolder.siteValue(profile), id: "1") == profile)
    }
}

/// A dictation's language set once more as its recording runs (WO-209): a website's, read after the start.
@Suite struct PipelineLanguageTests {
    /// Answers with the language it's asked in.
    private struct Listener: SpeechToTextRoute {
        func transcribeDetailedWithRetry(samples: [Int16], options: APIClient.TranscriptionOptions, policy: RetryPolicy,
                                         onRetry: ((Int, APIError) -> Void)?) async throws -> APIClient.TranscriptionResult {
            APIClient.TranscriptionResult(text: options.language ?? "auto", usage: nil)
        }
    }

    private func pipeline(speculate: Bool = true) -> TranscriptionPipeline {
        TranscriptionPipeline(client: Listener(), options: .init(model: "m", language: "en"), speculate: speculate)
    }

    private func tone(_ seconds: Double) -> [Int16] {
        (0..<AudioFormat.sampleCount(forSeconds: seconds)).map { Int16(6000 * sin(Double($0) * 0.2)) }
    }

    @Test func theWholeRecordingIsHeardInIt() async throws {
        let german = pipeline()
        german.append(tone(0.3))
        #expect(german.useLanguage("de", offline: nil))
        german.append(tone(1))
        #expect(try await german.finish() == "de")

        let detecting = pipeline()
        #expect(detecting.useLanguage("", offline: nil))
        detecting.append(tone(1))
        #expect(try await detecting.finish() == "auto")
    }

    @Test func notOnceAnythingWasAsked() async throws {
        let long = pipeline(speculate: false)
        long.append(tone(63))
        #expect(!long.useLanguage("de", offline: nil))
        _ = try await long.finish()
        #expect(long.completedTranscripts().values.allSatisfy { $0 == "en" })

        let ended = pipeline()
        ended.append(tone(1))
        ended.endRecording()
        #expect(!ended.useLanguage("de", offline: nil))
        #expect(try await ended.finish() == "en")

        let cancelled = pipeline()
        cancelled.cancel()
        #expect(!cancelled.useLanguage("de", offline: nil))
    }
}
