using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace TypelessCore.Tests;

/// <summary>What the copied diagnostics take from the event log: <c>testdata/crash-event.xml</c>, a made-up entry in Windows' format.</summary>
public class CrashEventTests
{
    private static string Sample([CallerFilePath] string source = "") =>
        System.IO.File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "crash-event.xml"));

    private static Diagnostics.Crash? Parse(string xml) => CrashEvent.Parse(xml, "OpenTypeless.exe");

    private static void IsTheSample(Diagnostics.Crash? crash)
    {
        Assert.NotNull(crash);
        Assert.Equal(1796402520000, crash.EpochMilliseconds);
        Assert.Equal("4.13.0.0", crash.Version);
        Assert.Equal("0xc000027b", crash.Exception);
        Assert.Equal("Microsoft.UI.Xaml.dll 3.1.8.0 +0x398c12", Assert.Single(crash.Frames));
    }

    [Fact]
    public void WhatStoppedItAndWhere() => IsTheSample(Parse(Sample()));

    [Fact]
    public void ValuesWithoutNamesAreReadByTheirPlace() => IsTheSample(Parse(Regex.Replace(Sample(), "<Data Name='[A-Za-z]+'>", "<Data>")));

    [Fact]
    public void NothingPrivateGetsThrough()
    {
        var report = Diagnostics.Report(new Diagnostics.Input { Crash = Parse(Sample()) });
        Assert.Contains("Last crash: 2026-12-04T16:42:00.000Z, version 4.13.0.0\n  exception: 0xc000027b\n  module:\n    Microsoft.UI.Xaml.dll 3.1.8.0 +0x398c12\n", report);
        Assert.DoesNotContain("somebody", report, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("KERNELBASE.dll", @"C:\WINDOWS\System32\KERNELBASE.dll", "KERNELBASE.dll 3.1.8.0 +0x398c12")]
    [InlineData("OpenTypeless.exe", "", "OpenTypeless.exe 3.1.8.0 +0x398c12")]
    [InlineData("SomebodysHook.dll", @"C:\Program Files\Somebody\SomebodysHook.dll", "another module +0x398c12")]
    [InlineData("Somebodys.ime", @"C:\Windows\System32\Somebodys.ime", "another module +0x398c12")]
    [InlineData("unknown", "unknown", "another module +0x398c12")]
    public void SomebodyElsesModuleHasNoName(string name, string path, string frame)
    {
        var xml = Sample().Replace(@"C:\Users\somebody\AppData\Local\Programs\OpenTypeless\Microsoft.UI.Xaml.dll", path)
            .Replace("Microsoft.UI.Xaml.dll", name);
        Assert.Equal(frame, Assert.Single(Parse(xml)!.Frames));
    }

    [Fact]
    public void WhatIsNoCrashOfThisAppGivesNothing()
    {
        Assert.Null(Parse(""));
        Assert.Null(Parse("<Event/>"));
        Assert.Null(Parse(Sample()[..900]));
        Assert.Null(Parse(Sample().Replace(">OpenTypeless.exe<", ">Other.exe<")));
        Assert.Null(Parse("<Event><EventData><Data Name='AppName'>OpenTypeless.exe</Data><Data Name='ExceptionCode'>none</Data></EventData></Event>"));
    }
}
