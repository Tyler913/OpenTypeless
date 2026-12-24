using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Settings for a website (WO-209), against the cases the macOS tests read too.</summary>
public class WebSiteTests
{
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "website-cases.json")))!;

    private static AppProfile Site(string host, string id = "S") => new() { Id = id, App = WebSite.Prefix + host, Name = host };

    [Fact]
    public void HostsMatchSharedCases()
    {
        foreach (var item in Cases()["hosts"]!.AsArray())
        {
            var text = (string)item!["text"]!;
            var (host, problem) = WebSite.Parse(text);
            Assert.True(host == (string?)item["host"], $"“{text}”: {host}");
            var name = problem?.ToString();
            Assert.True((name is null ? null : char.ToLowerInvariant(name[0]) + name[1..]) == (string?)item["problem"], $"“{text}”: {problem}");
            if (host is null) continue;
            Assert.Equal((string?)item["shown"] ?? host, WebSite.Shown(host));
            // What's kept reads as itself again, so a saved website is always found.
            Assert.Equal(host, WebSite.NewProfile(host).Site);
            Assert.Equal(WebSite.Shown(host), WebSite.NewProfile(host).Name);
        }
    }

    [Fact]
    public void RulesMatchSharedCases()
    {
        foreach (var item in Cases()["rules"]!.AsArray())
        {
            var profiles = item!["sites"]!.AsArray().Select((s, i) => Site((string)s!, i.ToString())).ToList();
            Assert.True(WebSite.Matching((string?)item["host"], profiles)?.Id == ((int?)item["expected"])?.ToString(), item.ToJsonString());
        }
    }

    [Fact]
    public void OnlyAKnownBrowserIsAskedAndOnlyWhileAWebsiteHasSettings()
    {
        foreach (var item in Cases()["asks"]!.AsArray())
        {
            var profiles = item!["apps"]!.AsArray().Select(a => new AppProfile { App = (string)a!, Name = "A" });
            Assert.True(WebSite.Asks((string?)item["app"], profiles) == (bool)item["expected"]!, item.ToJsonString());
        }
    }

    [Fact]
    public void AWebsitesSettingsNeverSayWhichWebsite()
    {
        var site = Site("mail.example.com", "SITE-1") with { PressEnter = true, Language = "de", Strength = PolishStrength.Light, Instructions = " Formal. ", ModeId = "M" };
        var settings = new DictationSettings(true, false, "en", "Short.").Applying(site, "Chrome.exe");
        Assert.Null(settings.ProfileId);
        Assert.Null(settings.ProfileName);
        Assert.DoesNotContain("example", settings.ToString());
        Assert.DoesNotContain("SITE-1", settings.ToString());
        Assert.Equal("chrome", settings.SiteBrowser);
        Assert.Equal((true, "de", PolishStrength.Light, "Short.\nFormal.", "Formal.", "M"),
                     (settings.PressEnter, settings.Language, settings.Strength, settings.ExtraInstructions, settings.AppPreferences, settings.ModeId));
    }

    [Fact]
    public void AWebsitesSettingsSuitItsBrowserOnly()
    {
        AppProfile[] profiles = [Site("mail.google.com"), new() { Id = "C", App = "chrome.exe", Name = "Chrome" }];
        var global = new DictationSettings(true, false, "", "");
        var settings = global.Applying(profiles[0], "chrome.exe");
        Assert.True(settings.Suit("Chrome.exe", profiles));
        Assert.False(settings.Suit("msedge.exe", profiles));
        Assert.False(settings.Suit("notepad.exe", profiles));
        Assert.False(settings.Suit(null, profiles));
        // The other way round goes by the apps, as it always has: the browser's own settings are what's known of it.
        Assert.True(global.Applying(profiles[1], "chrome.exe").Suit("chrome.exe", profiles));
        Assert.False(global.Suit("chrome.exe", profiles));
        Assert.True(global.Suit("msedge.exe", profiles));
    }

    [Fact]
    public void AWebsiteIsNoApp()
    {
        // What a version from before websites does with one: it looks for the app in front, and finds none by this name.
        AppProfile[] profiles = [Site("chrome"), Site("mail.google.com")];
        foreach (var app in new[] { "chrome.exe", "chrome", "mail.google.com", "com.apple.mail", "com.google.Chrome" })
            Assert.Null(AppProfile.Matching(app, profiles));
        Assert.Null(new AppProfile { App = "com.apple.mail" }.Site);
        Assert.Null(new AppProfile { App = "" }.Site);
        // And it keeps the entry as it is.
        var saved = AppProfile.ListToJson(profiles).ToJsonString();
        Assert.Equal(saved, AppProfile.ListToJson(AppProfile.ListFromJson(JsonNode.Parse(saved))).ToJsonString());
    }

    [Fact]
    public void AWebsitesModeRunsWhileItIsThereAndOn()
    {
        var mode = new CustomMode("M", "Email reply", "Write a reply.");
        var settings = new DictationSettings(true, false, "", "").Applying(Site("mail.google.com") with { ModeId = "M" }, "chrome.exe");
        Assert.Equal(mode, settings.CustomModeIn([mode]));
        Assert.Null(settings.CustomModeIn([mode with { IsOn = false }]));
        Assert.Null(settings.CustomModeIn([]));
        Assert.Equal("deleted", AppProfile.ModeChoiceOf(settings.ModeId, []).CaseName);
    }

    [Fact]
    public void WhatASyncBringsKeepsEachPlaceAndId()
    {
        AppProfile slack = new() { Id = "1", App = "slack.exe", Name = "Slack" }, mail = Site("mail.google.com", "2"),
                   word = new() { Id = "3", App = "winword.exe", Name = "Word" }, git = Site("github.com", "4");
        AppProfile[] current = [slack, mail, word, git];
        var held = SyncFolder.ProfileItems(current, "Windows");
        Assert.Equal(["slack", "word"], held["profiles"].Select(i => i.Key));
        Assert.Equal(["mail.google.com", "github.com"], held[SyncFolder.Sites].Select(i => i.Key));
        Assert.DoesNotContain("windowsApp", held[SyncFolder.Sites][0].Value.ToJsonString());

        // The same things back: nothing moved.
        Assert.Equal(current, SyncFolder.MergedProfiles(current, held["profiles"], held[SyncFolder.Sites], "Windows"));
        // One website changed, one gone, a new one last; the apps, which didn't change, stay.
        var enter = (JsonObject)held[SyncFolder.Sites][0].Value.DeepClone();
        enter["pressEnter"] = true;
        var merged = SyncFolder.MergedProfiles(current, null,
            [new("mail.google.com", enter), new("xn--mnchen-3ya.de", new JsonObject { ["site"] = "xn--mnchen-3ya.de" })], "Windows");
        Assert.Equal([slack, mail with { PressEnter = true }, word], merged.Take(3));
        Assert.Equal(("site:xn--mnchen-3ya.de", "münchen.de"), (merged[3].App, merged[3].Name));
        Assert.Equal(4, merged.Count);
        // And the apps' change leaves the websites.
        Assert.Equal([mail, git], SyncFolder.MergedProfiles(current, [], null, "Windows"));
    }

    [Fact]
    public void AWebsiteComesBackWhole()
    {
        var site = WebSite.NewProfile("mail.google.com") with
        {
            Id = "1", Instructions = "Formal.", Strength = PolishStrength.Polished, PressEnter = false, Language = "de",
            Layout = TextLayout.Natural, ModeId = "M",
        };
        Assert.Equal(site, SyncFolder.SiteProfile(SyncFolder.SiteValue(site), "1"));
    }
}

/// <summary>A dictation's language set once more as its recording runs (WO-209): a website's, read after the start.</summary>
public class PipelineLanguageTests
{
    /// <summary>Answers with the language it's asked in, or fails as when there's no network.</summary>
    private sealed class Listener(bool fails = false) : ISpeechTranscriber
    {
        public Task<TranscriptionResult> TranscribeDetailedWithRetry(short[] samples, TranscriptionOptions options, RetryPolicy? policy = null,
                                                                     Action<int, ApiException>? onRetry = null,
                                                                     CancellationToken cancellationToken = default) =>
            fails ? throw ApiException.Network("offline", offline: NetworkFailure.NoConnection)
                  : Task.FromResult(new TranscriptionResult(options.Language ?? "auto", null));
    }

    private static OfflineFallbackRoute Offline(string language, bool ready) =>
        new(new Listener(), new TranscriptionOptions("", language), () => ready, () => false);

    private static void Feed(TranscriptionPipeline pipeline, double seconds) => pipeline.Append(ChunkerTests.Signal(seconds, []));

    [Fact]
    public async Task TheWholeRecordingIsHeardInIt()
    {
        var pipeline = new TranscriptionPipeline(new Listener(), new TranscriptionOptions("m", "en"));
        Feed(pipeline, 0.3);
        Assert.True(pipeline.UseLanguage("de", null));
        Feed(pipeline, 1);
        Assert.Equal("de", await pipeline.Finish());

        var detecting = new TranscriptionPipeline(new Listener(), new TranscriptionOptions("m", "en"));
        Assert.True(detecting.UseLanguage("", null));
        Feed(detecting, 1);
        Assert.Equal("auto", await detecting.Finish());
    }

    [Fact]
    public async Task SoAreTheBackupAndTheModelOnThisComputer()
    {
        var backed = new TranscriptionPipeline(new Listener(fails: true), new TranscriptionOptions("m", "en"), policy: new RetryPolicy(MaxAttempts: 1),
                                               backup: new TranscriptionRoute(new Listener(), new TranscriptionOptions("b", "en")));
        Assert.True(backed.UseLanguage("de", null));
        Feed(backed, 1);
        Assert.Equal("de", await backed.Finish());

        var alone = new TranscriptionPipeline(new Listener(fails: true), new TranscriptionOptions("m", "en"), policy: new RetryPolicy(MaxAttempts: 1),
                                              offline: Offline("en", ready: false));
        Assert.True(alone.UseLanguage("de", Offline("de", ready: true)));
        Feed(alone, 1);
        Assert.Equal("de", await alone.Finish());
        Assert.Equal([0], alone.OfflineChunks());
    }

    [Fact]
    public async Task NotOnceAnythingWasAsked()
    {
        var pipeline = new TranscriptionPipeline(new Listener(), new TranscriptionOptions("m", "en"), speculate: false);
        Feed(pipeline, 63);
        Assert.False(pipeline.UseLanguage("de", null));
        await pipeline.Finish();
        Assert.All(pipeline.CompletedTranscripts().Values, text => Assert.Equal("en", text));

        var ended = new TranscriptionPipeline(new Listener(), new TranscriptionOptions("m", "en"));
        Feed(ended, 1);
        ended.EndRecording();
        Assert.False(ended.UseLanguage("de", null));
        Assert.Equal("en", await ended.Finish());

        var cancelled = new TranscriptionPipeline(new Listener(), new TranscriptionOptions("m", "en"));
        cancelled.Cancel();
        Assert.False(cancelled.UseLanguage("de", null));
    }
}
