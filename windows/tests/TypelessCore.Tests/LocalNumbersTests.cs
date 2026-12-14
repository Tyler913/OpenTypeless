using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Numbers, money and sizes in each UI language (WO-39): both apps write the same characters.</summary>
public class LocalNumbersTests
{
    /// <summary>testdata/number-format-cases.json, shared with the macOS tests.</summary>
    private static JsonArray Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "number-format-cases.json")))!
            ["cases"]!.AsArray();

    [Fact]
    public void SharedCases()
    {
        var cases = Cases();
        Assert.True(cases.Count >= 100);
        foreach (var item in cases)
        {
            var language = Localization.ParseLanguage((string)item!["language"]!);
            Assert.NotEqual(AppLanguage.System, language);
            var numbers = new LocalNumbers(language);
            var kind = (string)item["kind"]!;
            var value = (double)item["value"]!;
            var text = kind switch
            {
                "count" => numbers.Count((long)value),
                "money" => numbers.Money(value),
                "spend" => numbers.Spend(value),
                "rate" => numbers.Rate(value),
                "ratio" => numbers.Ratio(value),
                "bytes" => numbers.Bytes((long)value),
                _ => throw new InvalidOperationException("unknown kind " + kind),
            };
            var expected = (string)item["text"]!;
            Assert.True(expected == text, $"{language.RawValue()} {kind} {value.ToString(CultureInfo.InvariantCulture)}: got {text}, expected {expected}");
        }
    }

    /// <summary>The judge's French examples (round 9): no "2,159" that reads as two point one five nine.</summary>
    [Fact]
    public void FrenchReadsAsFrench()
    {
        var french = new LocalNumbers(AppLanguage.Fr);
        Assert.Equal("2 159", french.Count(2159));
        Assert.Equal("1,5×", french.Ratio(1.5));
        Assert.Equal("0,0006 $US", french.Money(0.0006));
        Assert.Equal("90 Ko", french.Bytes(90_000));
    }

    /// <summary>English stays as it was before the formatter.</summary>
    [Fact]
    public void EnglishIsUnchanged()
    {
        var english = new LocalNumbers(AppLanguage.En);
        Assert.Equal("12,345", english.Count(12345));
        Assert.Equal("$1,234.50", english.Money(1234.5));
        Assert.Equal("<$0.01", english.Spend(0.004));
        Assert.Equal("$0.75", english.Rate(0.75));
    }
}
