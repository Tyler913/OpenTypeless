using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>When an update installs by itself, which one, and how its failures are counted.</summary>
public class SilentUpdateTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    /// <summary>testdata/silent-update-cases.json, shared with the macOS tests.</summary>
    private static JsonArray Cases(string key, [CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "silent-update-cases.json")))![key]!.AsArray();

    private static DateTimeOffset? Published(JsonNode? hours) => hours is null ? null : Now - TimeSpan.FromHours((double)hours);

    [Fact]
    public void DecisionsMatchSharedCases()
    {
        foreach (var item in Cases("decisions"))
        {
            var since = item!["sinceLoginSeconds"];
            var decision = SilentUpdate.Decide((bool)item["enabled"]!, Published(item["ageHours"]), Now, (int)item["failures"]!,
                                               (bool)item["busy"]!, (bool)item["windowOpen"]!, TimeSpan.FromMinutes((double)item["idleMinutes"]!),
                                               since is null ? null : TimeSpan.FromSeconds((double)since));
            Assert.True(string.Equals(decision.ToString(), (string)item["decision"]!, StringComparison.OrdinalIgnoreCase), $"{item["name"]}: {decision}");
        }
    }

    [Fact]
    public void WhatNeedsANewerSystemIsPassedOver()
    {
        foreach (var item in Cases("needs"))
        {
            var releases = new JsonArray();
            foreach (var release in item!["releases"]!.AsArray())
            {
                var version = (string)release![0]!;
                releases.Add(new JsonObject
                {
                    ["tag_name"] = version, ["name"] = version, ["body"] = "", ["html_url"] = $"https://example.com/{version}",
                    ["draft"] = false, ["prerelease"] = false,
                    ["published_at"] = Published(release[1])?.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                    ["assets"] = new JsonArray(new JsonObject
                    {
                        ["name"] = $"OpenTypeless-{version}-windows-x64.zip", ["size"] = 1, ["browser_download_url"] = $"https://example.com/{version}.zip",
                        ["digest"] = "sha256:" + new string(((string)release[2]!)[0], 64),
                    }),
                });
            }
            var list = UpdateCheck.Decode(releases.ToJsonString());
            var stored = ((string)item["stored"]!).Replace("A", new string('a', 64)).Replace("B", new string('b', 64));
            var needing = UpdateCheck.NeedingNewerSystem(stored, AppVersion.Parse((string)item["system"]!)!);
            var current = AppVersion.Parse((string)item["current"]!)!;
            var newest = UpdateCheck.Newest(list, "windows-x64", current, needing);
            Assert.True(newest?.Version.ToString() == (string?)item["newest"], $"{item["name"]}: {newest?.Version}");
            var picked = SilentUpdate.Pick(list, "windows-x64", current, null, Now, needing);
            Assert.True(picked?.Version.ToString() == (string?)item["picked"], $"{item["name"]}: {picked?.Version}");
        }
        foreach (var item in Cases("minimums"))
        {
            var after = UpdateCheck.AddingMinimum(AppVersion.Parse((string)item!["minimum"]!)!, (string)item["sha256"]!, (string)item["stored"]!);
            Assert.Equal((string)item["after"]!, after);
        }
    }

    [Fact]
    public void OnlyTheLastFiftyMinimumsAreKept()
    {
        var stored = "";
        for (var number = 0; number < 60; number++) stored = UpdateCheck.AddingMinimum(AppVersion.Parse("27.0")!, $"zip{number}", stored);
        var kept = UpdateCheck.NeedingNewerSystem(stored, AppVersion.Parse("26.0")!);
        Assert.Equal(Enumerable.Range(10, 50).Select(number => $"zip{number}").Order(), kept.Order());
    }

    /// <summary>What OpenTypeless.csproj writes into the file's version details; the project's own minimum has to be readable.</summary>
    [Fact]
    public void TheWindowsABuildNeedsIsReadFromItsComment()
    {
        foreach (var item in Cases("windowsMinimums"))
        {
            Assert.Equal((string?)item![1], UpdateCheck.MinimumWindows((string?)item[0])?.ToString());
        }
    }

    [Fact]
    public void PicksMatchSharedCases()
    {
        foreach (var item in Cases("picks"))
        {
            var releases = new JsonArray();
            foreach (var release in item!["releases"]!.AsArray())
            {
                var version = (string)release![0]!;
                releases.Add(new JsonObject
                {
                    ["tag_name"] = version, ["name"] = version, ["body"] = "", ["html_url"] = $"https://example.com/{version}",
                    ["draft"] = false, ["prerelease"] = false,
                    ["published_at"] = Published(release[1])?.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                    ["assets"] = new JsonArray(new JsonObject
                    {
                        ["name"] = $"OpenTypeless-{version}-windows-x64.zip", ["size"] = 1, ["browser_download_url"] = $"https://example.com/{version}.zip",
                    }),
                });
            }
            var picked = SilentUpdate.Pick(UpdateCheck.Decode(releases.ToJsonString()), "windows-x64", AppVersion.Parse((string)item["current"]!)!,
                                           AppVersion.Parse((string?)item["skipped"]), Now);
            Assert.True(picked?.Version.ToString() == (string?)item["picked"], $"{item["name"]}: {picked?.Version}");
        }
    }

    [Fact]
    public void FailuresMatchSharedCases()
    {
        foreach (var item in Cases("failures"))
        {
            var stored = (string)item!["stored"]!;
            var version = AppVersion.Parse((string)item["version"]!)!;
            Assert.Equal((int)item["count"]!, SilentUpdate.Failures(stored, version));
            Assert.Equal((string)item["after"]!, SilentUpdate.AddingFailure(stored, version));
        }
    }

    [Fact]
    public void OnlyThisComputerCanServeATestFeed()
    {
        foreach (var item in Cases("feeds")) Assert.Equal((bool)item![1]!, UpdateCheck.TestFeed((string?)item[0]) != null);
    }
}
