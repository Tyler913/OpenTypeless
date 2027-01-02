using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

public class DiagnosticsTests
{
    /// <summary>testdata/diagnostics-cases.json, shared with the macOS tests so both apps write the same log and report.</summary>
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "diagnostics-cases.json")))!
            .AsObject();

    private static JsonArray List(string key) => Cases()[key]!.AsArray();

    [Fact]
    public void Timestamps()
    {
        foreach (var item in List("timestamps"))
        {
            var ms = (long)item!["ms"]!;
            Assert.Equal((string)item["text"]!, Diagnostics.Timestamp(ms));
        }
    }

    [Fact]
    public void LogLines()
    {
        foreach (var item in List("logLines"))
        {
            var line = Diagnostics.LogLine((long)item!["ms"]!, (string)item["category"]!, (string)item["message"]!);
            Assert.True((string)item["line"]! == line, $"{(string?)item["name"]}: {line}");
        }
    }

    [Fact]
    public void Redaction()
    {
        var cases = List("redact");
        Assert.True(cases.Count >= 15);
        foreach (var item in cases)
        {
            var name = (string?)item!["name"];
            var output = (string)item["output"]!;
            var actual = Diagnostics.Redact((string)item["input"]!);
            Assert.True(output == actual, $"{name}: {actual}");
            // Redacting twice changes nothing more.
            Assert.True(output == Diagnostics.Redact(output), $"{name}: not idempotent");
        }
    }

    [Fact]
    public void ErrorKinds()
    {
        foreach (var item in List("errorKinds"))
        {
            Assert.Equal((string?)item!["kind"], Diagnostics.ErrorKind((string?)item["message"]));
        }
    }

    [Fact]
    public void Markers()
    {
        foreach (var item in List("markers"))
        {
            var name = (string?)item!["name"];
            var parsed = Diagnostics.ParseMarker((string)item["text"]!);
            if ((long?)item["ms"] is not { } ms)
            {
                Assert.True(parsed == null, $"{name}");
                continue;
            }
            var expected = new Diagnostics.UncleanExit(ms, (string?)item["detail"], (long?)item["responsive"]);
            Assert.True(expected == parsed, $"{name}: {parsed}");
            Assert.True((string)item["write"]! == Diagnostics.MarkerText(expected), $"{name}: written");
            Assert.True(expected == Diagnostics.ParseMarker(Diagnostics.MarkerText(expected)), $"{name}: round trip");
        }
    }

    [Fact]
    public void Visibility()
    {
        foreach (var item in List("visible"))
        {
            var marker = new Diagnostics.UncleanExit((long)item!["markerMs"]!, null, (long?)item["responsiveMs"]);
            var now = (long)item["nowMs"]!;
            Assert.True((bool)item["visible"]! == Diagnostics.UncleanExitVisible(marker, now), $"{now}");
        }
    }

    [Fact]
    public void Summaries()
    {
        foreach (var item in List("summaries"))
        {
            var exit = new Diagnostics.UncleanExit((long)item!["ms"]!, (string?)item["detail"], (long?)item["responsive"]);
            Assert.Equal((string)item["text"]!, Diagnostics.UncleanExitSummary(exit));
        }
    }

    [Fact]
    public void LogDays()
    {
        foreach (var item in List("logDays"))
        {
            Assert.Equal((string)item!["day"]!, Diagnostics.LogDay((long)item["ms"]!, (int)item["offset"]!));
        }
        foreach (var item in List("logFileNames"))
        {
            var name = (string)item!["name"]!;
            Assert.True((string?)item["day"] == Diagnostics.LogDayOfFile(name), name);
            if ((string?)item["day"] is { } day) Assert.Equal(name, Diagnostics.LogFileName(day));
        }
    }

    [Fact]
    public void ExpiredLogs()
    {
        foreach (var item in List("expiredLogs"))
        {
            var names = item!["names"]!.AsArray().Select(n => (string)n!).ToList();
            var expected = item["expired"]!.AsArray().Select(n => (string)n!).ToList();
            Assert.Equal(expected, Diagnostics.ExpiredLogFiles(names, (long)item["nowMs"]!, (int)item["offset"]!));
        }
    }

    [Fact]
    public void LogWrites()
    {
        foreach (var item in List("logWrites"))
        {
            var expected = (string)item!["result"]! switch
            {
                "line" => Diagnostics.LogWrite.Line,
                "fullNote" => Diagnostics.LogWrite.FullNote,
                _ => Diagnostics.LogWrite.Nothing,
            };
            Assert.Equal(expected, Diagnostics.LogWriteFor((long)item["fileBytes"]!, (int)item["lineBytes"]!, (bool)item["noted"]!));
        }
    }

    [Fact]
    public void Hangs()
    {
        foreach (var item in List("hangs"))
        {
            var seconds = (double)item!["seconds"]!;
            var lines = (int)item["lines"]!;
            Assert.True((bool)item["due"]! == Diagnostics.HangLineDue(seconds, lines), $"{seconds} s after {lines}");
        }
        foreach (var item in List("hangMessages"))
        {
            Assert.Equal((string)item!["text"]!, Diagnostics.HangMessage((string)item["thread"]!, (double)item["seconds"]!,
                                                                       (string?)item["step"], (double?)item["stepSeconds"]));
        }
    }

    [Fact]
    public void Seconds()
    {
        foreach (var item in List("seconds"))
        {
            var value = (double)item!["value"]!;
            Assert.Equal((string)item["text"]!, Diagnostics.Seconds(value));
        }
    }

    [Fact]
    public void Reports()
    {
        foreach (var item in List("reports"))
        {
            var name = (string?)item!["name"];
            var input = Input(item["input"]!.AsObject());
            if ((int?)item["generateDictations"] is { } dictations)
            {
                input.Dictations.AddRange(Enumerable.Range(1, dictations).Select(i => new Diagnostics.Dictation($"d{i}", "done", 1)));
            }
            if ((int?)item["generateLog"] is { } lines)
            {
                input.Log.AddRange(Enumerable.Range(1, lines).Select(i => $"line {i}"));
            }
            var report = Diagnostics.Report(input);
            if (item["expected"] is JsonArray expected)
            {
                var wanted = string.Join("\n", expected.Select(n => (string)n!)) + "\n";
                Assert.True(wanted == report, $"{name}:\n{report}");
            }
            foreach (var text in item["contains"]?.AsArray() ?? new JsonArray())
            {
                Assert.True(report.Contains((string)text!, StringComparison.Ordinal), $"{name}: missing {(string)text!}");
            }
            foreach (var text in item["absent"]?.AsArray() ?? new JsonArray())
            {
                Assert.False(report.Contains((string)text!, StringComparison.Ordinal), $"{name}: has {(string)text!}");
            }
        }
    }

    /// <summary>
    /// The report is built from names, states and numbers only: none of <see cref="Diagnostics.Input"/>'s fields can hold
    /// what was dictated, typed, selected or copied, nor a key. A new field must be added here, after checking it can't.
    /// </summary>
    [Fact]
    public void InputHasOnlyReviewedFields()
    {
        string[] input =
        [
            "Generated", "AppVersion", "Build", "Os", "Architecture", "UiLanguage", "SpeechEngine", "SttProvider", "SttModel",
            "SttKeySet", "CleanupEnabled", "CleanupProvider", "CleanupModel", "CleanupKeySet", "RetiringModels", "Hotkey", "Permissions",
            "UncleanExit", "Crash", "Reliability", "HistoryKept", "Dictations", "Log", "Home",
        ];
        string[] crash = ["EpochMilliseconds", "Version", "Exception", "Termination", "Stack", "Frames"];
        Assert.Equal(crash.Order(StringComparer.Ordinal).ToArray(),
                     typeof(Diagnostics.Crash).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
        string[] figures = ["Days", "Finished", "Recovered", "WithoutCleanup", "Copied", "Failures", "MedianWait", "SlowWait"];
        Assert.Equal(figures.Order(StringComparer.Ordinal).ToArray(),
                     typeof(Reliability.Figures).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
        string[] dictation =
        [
            "Id", "Status", "Duration", "Transcription", "TranscriptionBackupChunks", "PolishFirstToken", "Polish",
            "PolishModel", "UsedBackup", "Delivered", "Delivery", "ErrorKind",
        ];
        Assert.Equal(input.Order(StringComparer.Ordinal).ToArray(),
                     typeof(Diagnostics.Input).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(dictation.Order(StringComparer.Ordinal).ToArray(),
                     typeof(Diagnostics.Dictation).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
    }

    private static Diagnostics.Input Input(JsonObject json)
    {
        var input = new Diagnostics.Input
        {
            Generated = (string?)json["generated"] ?? "",
            AppVersion = (string?)json["appVersion"] ?? "",
            Build = (string?)json["build"] ?? "",
            Os = (string?)json["os"] ?? "",
            Architecture = (string?)json["architecture"] ?? "",
            UiLanguage = (string?)json["uiLanguage"] ?? "",
            SpeechEngine = (string?)json["speechEngine"] ?? "",
            SttProvider = (string?)json["sttProvider"] ?? "",
            SttModel = (string?)json["sttModel"] ?? "",
            SttKeySet = (bool?)json["sttKeySet"] ?? false,
            CleanupEnabled = (bool?)json["cleanupEnabled"] ?? true,
            CleanupProvider = (string?)json["cleanupProvider"] ?? "",
            CleanupModel = (string?)json["cleanupModel"] ?? "",
            CleanupKeySet = (bool?)json["cleanupKeySet"] ?? false,
            RetiringModels = (json["retiringModels"]?.AsArray() ?? new JsonArray())
                .Select(n => new ModelRetirement.Notice((string?)n!["model"] ?? "", (string?)n["day"] ?? "")).ToList(),
            Hotkey = (string?)json["hotkey"] ?? "",
            HistoryKept = (string?)json["historyKept"] ?? "",
            Home = (string?)json["home"] ?? "",
        };
        foreach (var p in json["permissions"]?.AsArray() ?? new JsonArray())
        {
            input.Permissions.Add(new Diagnostics.Permission((string?)p!["name"] ?? "", (string?)p["state"] ?? ""));
        }
        if (json["uncleanExit"] is JsonObject exit)
        {
            input.UncleanExit = new Diagnostics.UncleanExit((long)exit["ms"]!, (string?)exit["detail"], (long?)exit["responsive"]);
        }
        if (json["crash"] is JsonObject crash)
        {
            input.Crash = new Diagnostics.Crash
            {
                EpochMilliseconds = (long?)crash["ms"],
                Version = (string?)crash["version"],
                Exception = (string?)crash["exception"],
                Termination = (string?)crash["termination"],
                Stack = (string?)crash["stack"],
                Frames = crash["frames"]!.AsArray().Select(frame => (string)frame!).ToList(),
            };
        }
        foreach (var f in json["reliability"]?.AsArray() ?? new JsonArray())
        {
            input.Reliability.Add(new Reliability.Figures((int)f!["days"]!)
            {
                Finished = (int)f["finished"]!,
                Recovered = (int)f["recovered"]!,
                WithoutCleanup = (int)f["withoutCleanup"]!,
                Copied = (int)f["copied"]!,
                Failures = f["failures"]!.AsArray().Select(c => new Reliability.Failure((string)c!["cause"]!, (int)c["count"]!)).ToList(),
                MedianWait = (double?)f["medianWait"],
                SlowWait = (double?)f["slowWait"],
            });
        }
        foreach (var d in json["dictations"]?.AsArray() ?? new JsonArray())
        {
            input.Dictations.Add(new Diagnostics.Dictation((string?)d!["id"] ?? "", (string?)d["status"] ?? "", (double?)d["duration"] ?? 0)
            {
                Transcription = (double?)d["transcription"],
                TranscriptionBackupChunks = (int?)d["transcriptionBackupChunks"],
                PolishFirstToken = (double?)d["polishFirstToken"],
                Polish = (double?)d["polish"],
                PolishModel = (string?)d["polishModel"],
                UsedBackup = (bool?)d["usedBackup"] ?? false,
                Delivered = (double?)d["delivered"],
                Delivery = (string?)d["delivery"],
                ErrorKind = (string?)d["errorKind"],
            });
        }
        foreach (var line in json["log"]?.AsArray() ?? new JsonArray()) input.Log.Add((string)line!);
        return input;
    }
}
