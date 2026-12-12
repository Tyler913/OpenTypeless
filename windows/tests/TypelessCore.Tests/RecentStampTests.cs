using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>The tray panel's short stamps: both apps pick the same kind for the same dictation.</summary>
public class RecentStampTests
{
    /// <summary>testdata/recent-stamp-cases.json, shared with the macOS tests so both apps say the same.</summary>
    private static JsonArray Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "recent-stamp-cases.json")))!
            ["cases"]!.AsArray();

    /// <summary>The fixture names IANA zones; Windows without ICU knows only its own names.</summary>
    private static TimeZoneInfo Zone(JsonNode item)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById((string)item["zone"]!);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById((string)item["windowsZone"]!);
        }
    }

    private static DateTimeOffset Parse(JsonNode? value) =>
        DateTimeOffset.Parse((string)value!, CultureInfo.InvariantCulture, DateTimeStyles.None);

    [Fact]
    public void SharedCases()
    {
        var cases = Cases();
        Assert.True(cases.Count >= 20);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var date = Parse(item["date"]);
            var stamp = RecentStamp.Of(date, Parse(item["now"]), Zone(item));
            Assert.True((string)item["kind"]! == RecentStamp.Name(stamp.Kind), $"{name}: got {RecentStamp.Name(stamp.Kind)}");
            Assert.Equal(date, stamp.Date);
        }
    }
}
