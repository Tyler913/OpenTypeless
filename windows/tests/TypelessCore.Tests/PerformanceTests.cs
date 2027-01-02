using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// Time budgets for the work that runs while the user dictates (on the capture thread, every 40 ms) and for work the
/// app does on the UI thread, where anything slow freezes the windows and the recording capsule.
///
/// Off by default: timings only mean something in an optimised build, so <c>scripts\perf.ps1</c> runs them in Release
/// (CI does too, and puts the results on the run's summary page). The inputs are sized so that work growing faster than
/// the input takes seconds instead of milliseconds, and budgets leave a wide margin for slow, shared CI machines.
/// The macOS suite (macos/PerfBench/Tests/PerformanceTests/PerformanceTests.swift) checks the same cases with the same numbers.
/// Answers speech-to-text through <see cref="MockOpenRouter"/>, so it shares the pipeline tests' serialized collection.
/// </summary>
[Collection("MockServer")]
[Trait("Category", "Timing")] // budgets: never under coverage (WO-129); they run with OPENTYPELESS_PERF=1 only
public class PerformanceTests
{
    /// <summary>
    /// The capture thread's work for each 40 ms block of a 20-minute dictation: hand the samples on through the sink,
    /// append them to the WAV file and the transcription pipeline, and measure the level for the capsule. The pipeline
    /// follows the pauses and, since the audio pauses every 2 s, cuts a chunk at about every fourth pause (once 8 s are
    /// pending) and transcribes the tail ahead of time at the others, about 450 times, all answered at once by the mock
    /// server while the blocks keep coming.
    /// </summary>
    [PerformanceFact]
    public void LiveAudioKeepsUpWithTheMicrophone()
    {
        var audio = Performance.Speech(minutes: 20);
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8(new JsonObject { ["text"] = "ok" }.ToJsonString()));
        // Twice, keeping the better result: a block that is slow by nature is slow both times, while a hiccup of a
        // shared CI machine rarely hits twice.
        double behind = double.MaxValue, total = double.MaxValue;
        for (var run = 0; run < 2; run++)
        {
            var (runBehind, runTotal, chunks) = Dictate(audio);
            Assert.True(chunks >= 40);
            behind = Math.Min(behind, runBehind);
            total = Math.Min(total, runTotal);
        }
        // Everything the thread does per block is in here, and the microphone fills the next block 40 ms after the last.
        // What loses audio is falling further behind than the capture buffers hold (200 ms), not one slow block: cutting a
        // chunk or starting a speculation copies about 1 MB, which a busy 2-core runner can stretch past 40 ms, and the
        // blocks waiting meanwhile are caught up at once. So the bound is how far the thread ever falls behind the
        // microphone, kept to one block; the total keeps the blocks' usual cost small.
        Performance.Check("Live audio: furthest behind the microphone", behind, budget: 40);
        Performance.Check("Live audio: 20 minutes, all blocks", total, budget: 1500);

        static (double Behind, double Total, int Chunks) Dictate(short[] audio)
        {
            var block = AudioFormat.SampleCount(0.04);
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
            try
            {
                var writer = new WavFileWriter(path);
                var pipeline = new TranscriptionPipeline(new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client()),
                                                         new TranscriptionOptions("m"));
                var sink = new AudioSink();
                sink.Begin(samples =>
                {
                    writer.Append(samples);
                    pipeline.Append(samples);
                });
                // How far the thread is behind the microphone after each block: a block's time past its 40 ms adds to it,
                // time to spare takes it back down to none.
                double lag = 0, behind = 0;
                Performance.CollectGarbage();
                var total = Performance.Time(() =>
                {
                    for (var offset = 0; offset + block <= audio.Length; offset += block)
                    {
                        var samples = audio.AsSpan(offset, block).ToArray();
                        var took = Performance.Time(() =>
                        {
                            sink.Deliver(samples);
                            AudioLevel.Rms(samples);
                        });
                        lag = Math.Max(0, lag + took - 40);
                        behind = Math.Max(behind, lag);
                    }
                });
                sink.End();
                writer.Close();
                pipeline.Finish().GetAwaiter().GetResult();
                return (behind, total, pipeline.CompletedTranscripts().Count);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    /// WO-208: what the release does on the UI thread before anything else can: the last chunk
    /// cut and handed on to be sent, and the recording's file, whose minutes the disk hasn't taken yet, left to be closed.
    /// </summary>
    [PerformanceFact]
    public async Task ReleaseSendsTheLastChunkAtOnce()
    {
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8(new JsonObject { ["text"] = "ok" }.ToJsonString()));
        var audio = Performance.Speech(minutes: 5);
        var block = AudioFormat.SampleCount(0.1);
        var best = double.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
            try
            {
                var writer = new WavFileWriter(path);
                var pipeline = new TranscriptionPipeline(new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client()),
                                                         new TranscriptionOptions("m"));
                for (var offset = 0; offset < audio.Length; offset += block)
                {
                    var part = audio.AsSpan(offset, Math.Min(block, audio.Length - offset));
                    writer.Append(part);
                    pipeline.Append(part);
                }
                var closed = Task.CompletedTask;
                best = Math.Min(best, Performance.Time(() =>
                {
                    pipeline.EndRecording();
                    closed = writer.CloseLater();
                }));
                await pipeline.Finish();
                await closed;
            }
            finally
            {
                File.Delete(path);
            }
        }
        Performance.Check("Release: the last chunk sent, the file left to close", best, budget: 8);
    }

    /// <summary>
    /// Re-transcribing a saved recording hands all of it to the chunker at once, on the UI thread. Cutting every
    /// 0.25–0.5 s instead of 18–28 s makes over 3,000 chunks out of 20 minutes, so any per-chunk work that grows with the
    /// recording (as removing each chunk from the front of the audio did) costs seconds.
    /// </summary>
    [PerformanceFact]
    public void ReTranscribingALongRecordingIsLinear()
    {
        var audio = Performance.Speech(minutes: 20);
        var chunks = 0;
        Performance.Measure("Re-transcribe: chunk 20 minutes at once", budget: 300,
            () => chunks = new Chunker(new Chunker.Config(MinSeconds: 0.25, MaxSeconds: 0.5, WindowSeconds: 0.05)).Append(audio).Count);
        Assert.True(chunks >= 2400);
    }

    /// <summary>
    /// When the user fixes a word in dictated text, the fix is found by comparing the whole dictation before and after,
    /// on the UI thread. A 20-minute dictation is about 3,000 English words or 5,000 Chinese characters.
    /// </summary>
    [PerformanceFact]
    public void LearningFromAFixInALongDictation()
    {
        string[] words = ["the", "quick", "brown", "fox", "jumps", "over", "a", "lazy", "dog", "while", "we", "talk",
                          "about", "shipping", "the", "next", "release", "on", "time"];
        var english = Enumerable.Range(0, 3000).Select(i => words[(i * 7 + i / 3) % words.Length]).ToArray();
        english[1500] = "TypeList";
        var inserted = string.Join(" ", english);
        english[1500] = "Typeless";
        var edited = string.Join(" ", english);
        List<string> learned = [];
        Performance.Measure("Learn from a fix: 20-minute English dictation", budget: 50,
            () => learned = CorrectionLearner.ReviewEdit(inserted, edited).Learnable.Select(c => c.Corrected).ToList());
        Assert.Equal(["Typeless"], learned);

        const string characters = "我们今天讨论一下这个项目的进展情况以及下一步的计划安排和具体细节";
        var chinese = string.Concat(Enumerable.Range(0, 5000).Select(i => characters[(i * 7 + i / 3) % characters.Length]));
        var heard = chinese[..2500] + "罗级鼠标" + chinese[2500..];
        var fixedText = chinese[..2500] + "罗技鼠标" + chinese[2500..];
        string? skipped = "not run";
        Performance.Measure("Learn from a fix: 20-minute Chinese dictation", budget: 50,
            () => skipped = CorrectionLearner.ReviewEdit(heard, fixedText).Skipped);
        Assert.Null(skipped);
    }

    /// <summary>
    /// Everything the Home page computes each time it's drawn (on macOS also while the pointer moves over the activity
    /// grid), after five years of dictating every day.
    /// </summary>
    [PerformanceFact]
    public void HomePageStatsAfterYearsOfUse()
    {
        var today = new DateOnly(2026, 9, 29);
        var ledger = new UsageLedger();
        for (var day = 0; day < 5 * 365; day++)
        {
            var date = today.AddDays(-day);
            for (var dictation = 0; dictation < 1 + day % 6; dictation++)
            {
                ledger.AddDictation(date, 20 + (day * 13 + dictation * 7) % 400, 30);
            }
            ledger.AddCost(date, 0.001, 0.002, 0);
        }
        var cells = 0;
        Performance.Measure("Home page: stats for five years of use", budget: 16, () =>
        {
            ledger.Totals();
            ledger.Today(today);
            ledger.Month(today);
            cells = ledger.Heatmap(today, 53, 0).Sum(week => week.Length);
        });
        Assert.Equal(53 * 7, cells);
    }

    /// <summary>
    /// Once the last answer is in, every part of a long dictation is checked against what was said before any of it goes
    /// in: 60 parts of 300 English words are about two hours of speech. Comparing them letter by letter took 0.8 s on macOS.
    /// </summary>
    [PerformanceFact]
    public void GuardsOnALongCleanUp()
    {
        string[] words = ["the", "quick", "brown", "fox", "jumps", "over", "a", "lazy", "dog", "while", "we", "talk",
                          "about", "shipping", "next", "release", "on", "time"];
        var said = Enumerable.Range(0, 300).Select(i => words[(i * 7 + i / 3) % words.Length]).ToList();
        var input = "um " + string.Join(" ", said) + " please";
        var output = string.Join(" ", said) + " thanks";
        Performance.Measure("Clean-up's guards: 60 parts of 300 words", budget: 400, () =>
        {
            for (var part = 0; part < 60; part++)
            {
                Assert.Null(Prompts.Fallback(input, output, truncated: false, context: "See you on Tuesday then"));
            }
        });
    }

    /// <summary>
    /// Snippets are expanded in the whole dictation between the clean-up and the paste, while the user waits for the
    /// text: 50 snippets in a dictation of about 24,000 characters with a trigger in every sentence.
    /// </summary>
    [PerformanceFact]
    public void SnippetsInALongDictation()
    {
        var snippets = Enumerable.Range(0, 50).Select(i => new Snippet { Trigger = $"trigger number {i}", Expansion = $"expansion {i}" }).ToList();
        var text = string.Concat(Enumerable.Repeat("我们今天讨论了缓存和数据库的性能，then trigger number 7 again. ", 400));
        var expanded = "";
        Performance.Measure("Snippets: 50 in a 24,000-character dictation", budget: 100,
            () => expanded = SnippetExpander.Expand(text, snippets));
        Assert.Equal(401, expanded.Split("expansion 7").Length);
    }

    /// <summary>Exporting History writes every dictation in one go: 5,000 dictations of 300–400 characters, in each format.</summary>
    [PerformanceFact]
    public void ExportingThousandsOfDictations()
    {
        var entry = new HistoryExport.Entry(DateTimeOffset.FromUnixTimeSeconds(1_791_786_725), 480, 42, "done",
                                            string.Concat(Enumerable.Repeat("明天下午三点开会，记得带上报告。", 20)),
                                            string.Concat(Enumerable.Repeat("嗯明天下午三点开会 记得带上那个报告", 20)), 0.0005);
        var entries = Enumerable.Repeat(entry, 5000).ToList();
        var bytes = 0;
        Performance.Measure("Export History: 5,000 dictations in every format", budget: 2000,
            () => bytes = Enum.GetValues<HistoryExport.Format>().Sum(format => HistoryExport.Data(entries, format).Length));
        Assert.True(bytes > 0);
    }

    /// <summary>
    /// WO-190: Words at its limit, 1,000 words, 300 of them learned and 100 pairs. The rows are worked out when the words
    /// change, each with its text folded for the search; a keystroke in the field is one search of them, whose budget is
    /// half a frame at 60 Hz, which leaves the other half for the rows in sight. The Mac's suite has the same case.
    /// </summary>
    [PerformanceFact]
    public void AThousandWordsWhileTyping()
    {
        var learned = Enumerable.Range(0, 300).Select(i => new LearnedTerm
        {
            Term = $"Storybook {i / 3 * 10 + i % 3 + 2}", HeardAs = [$"story brook {i}", $"stormy book {i}"], Date = DateTimeOffset.UnixEpoch.AddDays(i),
        }).ToList();
        var vocabulary = Enumerable.Range(0, VocabularyTransfer.MaxTerms)
            .Select(i => i % 10 == 1 ? $"type list {i} → Typeless {i}" : $"Storybook {i}").ToList();
        List<WordList.Row> rows = [];
        Performance.Measure("Words: the rows of 1,000 words", budget: 40, () => rows = WordList.Rows(vocabulary, learned));
        Assert.Equal(VocabularyTransfer.MaxTerms, rows.Count);
        Assert.Equal(300, rows.Count(row => row.Learned != null));
        Performance.Measure("Words: a keystroke's search of 1,000 words", budget: 8,
            () => Assert.NotEmpty(WordList.Shown(rows, WordFilter.All, "brook 7")));
        Performance.Measure("Words: a segment of 1,000 words", budget: 8,
            () => Assert.Equal(100, WordList.Shown(rows, WordFilter.Replacements, "").Count));
    }

    /// <summary>
    /// WO-215: which of 1,000 rows a list makes and which of its own it re-uses, at a keystroke with the usual 40 of them there,
    /// and with all of them there, for a screen reader.
    /// </summary>
    [PerformanceFact]
    public void WhichOfAThousandRowsAreMade()
    {
        var heights = Enumerable.Repeat(45.0, 1000).ToList();
        var few = Enumerable.Range(0, 40).Select(i => new ListRows.Held(i % 5 == 0 ? i : -1)).ToList();
        Performance.Measure("Lists: a keystroke's rows, 40 of 1,000 there", budget: 1, () =>
        {
            var (from, to) = ListRows.Within(heights, 0, 610);
            Assert.Equal(40, ListRows.Arrange(few, Enumerable.Range(from, to - from).ToList()).Count(slot => slot.From >= 0));
        });
        var all = Enumerable.Range(0, 1000).Select(i => new ListRows.Held(i % 3 == 0 ? i : -1)).ToList();
        var wanted = Enumerable.Range(0, 1000).Where(i => i % 3 == 0 || i % 7 == 0).ToList();
        Performance.Measure("Lists: the same with all 1,000 there", budget: 8, () => Assert.Equal(1000, ListRows.Arrange(all, wanted).Count));
    }

    /// <summary>
    /// WO-189: a model picker over 500 models (OpenRouter lists about 400) and the newest dictations: what it works out as
    /// it opens, and a keystroke's search. Its rows, marks and prices are made as they come on screen.
    /// </summary>
    [PerformanceFact]
    public void FiveHundredModelsInThePicker()
    {
        var models = Enumerable.Range(0, 500).Select(i => new ModelInfo($"maker-{i % 40}/model-{i}-flash-lite", $"Maker {i % 40}: Model {i} Flash Lite")).ToList();
        // The worst case for Used lately: none of them is this provider's, so all are looked at.
        var used = Enumerable.Repeat<string?>("other/model", ModelChoices.RecordsRead).ToList();
        Performance.Measure("Model picker: opening on 500 models", budget: 8, () =>
        {
            Assert.Empty(ModelChoices.Recent(used, models));
            Assert.Empty(ModelChoices.SharedNames(models));
            Assert.Equal(500, ModelChoices.Of(models, [], "").Others.Count);
        });
        Performance.Measure("Model picker: a keystroke's search of 500 models", budget: 16,
            () => Assert.NotEmpty(ModelChoices.Of(models, [models[7].Id], "flash 7").Recent));
    }

    /// <summary>
    /// History at launch with 10,000 dictations kept (text is kept forever; WO-56), each about 2 KB of text: the UI
    /// thread reads only the newest <see cref="HistoryLoading.FirstPage"/> (listing the folders, picking the newest and
    /// decoding them), and the rest is read on a background thread, spread over the cores.
    /// </summary>
    [PerformanceFact]
    public void HistoryLaunchWithTenThousandDictations()
    {
        var root = SeededHistory.Create(10_000);
        try
        {
            List<string> others = [];
            Performance.Measure("History launch: newest 200 of 10,000 dictations (UI thread)", budget: 150, () =>
            {
                var (first, rest) = HistoryLoading.Split(Directory.EnumerateDirectories(root).Select(Path.GetFileName)!);
                var records = HistoryLoading.ConcurrentMap(first, name => SeededHistory.Read(Path.Combine(root, name)))
                    .OfType<SeededHistory.Record>().OrderByDescending(r => r.Date).ToList();
                Assert.Equal(HistoryLoading.FirstPage, records.Count);
                others = rest;
            });
            Performance.Measure("History launch: the other 9,800 (background)", budget: 3000, () =>
                Assert.Equal(9_800, HistoryLoading.ConcurrentMap(others, name => SeededHistory.Read(Path.Combine(root, name))).Count(r => r != null)), runs: 2);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>WO-185: a list of 500 notes filters within a frame, whatever is typed.</summary>
    [PerformanceFact]
    public void ScratchpadSearch()
    {
        var notes = ScratchpadTests.FiveHundredNotes();
        var search = new ScratchpadSearch();
        search.Hits("warm", notes); // the notes folded, as the first key does
        foreach (var (query, count) in ScratchpadTests.FiveHundredQueries)
        {
            var hits = 0;
            Performance.Measure($"Scratchpad: 500 notes, \"{query}\"", budget: 16, () => hits = search.Hits(query, notes)!.Count, runs: 20);
            Assert.Equal(count, hits);
        }
    }

    /// <summary>
    /// History's search over 10,000 dictations of about 2 KB each (WO-56): folding them all once, the first time the page
    /// is shown (off the UI thread); a rebuild after a new dictation; and a keystroke's search, debounced, also off it.
    /// </summary>
    [PerformanceFact]
    public void SearchingTenThousandDictations()
    {
        var documents = Enumerable.Range(0, 10_000).Select(i =>
        {
            var (raw, cleaned) = SeededHistory.Texts(i);
            return new HistorySearchIndex.Document(i.ToString(CultureInfo.InvariantCulture), [cleaned, raw]);
        }).ToList();
        var index = HistorySearchIndex.Empty;
        Performance.Measure("History search: index 10,000 dictations (background)", budget: 2000,
            () => index = HistorySearchIndex.Empty.Updated(documents), runs: 2);
        var withNew = documents.Prepend(new HistorySearchIndex.Document("new", ["a brand new dictation"])).ToList();
        Performance.Measure("History search: re-index after a new dictation (background)", budget: 100,
            () => Assert.Equal(10_001, index.Updated(withNew).Count));
        List<string>? found = null;
        Performance.Measure("History search: a keystroke over 10,000 dictations", budget: 30, () =>
        {
            found = index.Matches("Budget 7");
            Assert.NotNull(index.Matches("季度预算"));
            Assert.NotNull(index.Matches("no such words anywhere"));
        });
        // "budget 7", "budget 70"…, "budget 7000"…: 1 + 10 + 100 + 1000 numbers start with 7.
        Assert.Equal(1_111, found!.Count);
    }

    /// <summary>
    /// History's detail with a file's three kept versions of 60,000 characters each (WO-164), drawn on the UI thread on
    /// every update: each version's key, whether it folds and scrolls, and its folded preview, from one walk that stops
    /// early. The budget is one frame at 60 Hz (WO-176; the Mac's suite has the same case).
    /// </summary>
    [PerformanceFact]
    public void DrawingThreeLongVersions()
    {
        var at = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
        var versions = new[] { "We moved the launch to March. ", "今天的会议改到下午三点。", "Meeting notes\n- Budget approved\n" }
            .Select((unit, i) => new EarlierVersion
            {
                Text = string.Concat(Enumerable.Repeat(unit, 60_000 / unit.Length + 1))[..60_000],
                Label = "",
                At = at.AddMinutes(i),
            })
            .ToList();
        var previews = 0;
        Performance.Measure("History: three 60,000-character versions drawn", budget: 16, () =>
        {
            previews = 0;
            foreach (var version in versions) previews += RedoVersions.Display(version).Preview.Length;
        });
        Assert.True(previews <= 3 * (RedoVersions.FoldedLines + 1) * RedoVersions.CharactersPerLine);
    }
}

/// <summary>A History folder of seeded dictations, saved as the apps save them (<c>Sessions\&lt;id&gt;\session.json</c>).</summary>
internal static class SeededHistory
{
    internal sealed class Record
    {
        [System.Text.Json.Serialization.JsonPropertyName("id")] public string Id { get; set; } = "";
        [System.Text.Json.Serialization.JsonPropertyName("date")] public DateTimeOffset Date { get; set; }
        [System.Text.Json.Serialization.JsonPropertyName("status")] public string Status { get; set; } = "";
        [System.Text.Json.Serialization.JsonPropertyName("rawText")] public string RawText { get; set; } = "";
        [System.Text.Json.Serialization.JsonPropertyName("polishedText")] public string? PolishedText { get; set; }
        [System.Text.Json.Serialization.JsonPropertyName("duration")] public double Duration { get; set; }
        [System.Text.Json.Serialization.JsonPropertyName("chunkTexts")] public Dictionary<int, string> ChunkTexts { get; set; } = new();
    }

    /// <summary>About 2 KB of text: a transcript and its clean-up of about 1,000 characters each, mixed Chinese and English.</summary>
    public static (string Raw, string Cleaned) Texts(int i)
    {
        var raw = string.Concat(Enumerable.Range(0, 12).Select(n => $"嗯那个季度预算 budget {i} 我们下周再讨论 um the release plan part {n} ok "));
        var cleaned = string.Concat(Enumerable.Range(0, 12).Select(n => $"季度预算（Budget {i}）下周再讨论。The release plan, part {n}. "));
        return (raw, cleaned);
    }

    public static string Create(int count)
    {
        var root = Path.Combine(Path.GetTempPath(), "history-" + Guid.NewGuid().ToString("N"));
        var start = new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < count; i++)
        {
            var date = start.AddMinutes(-17 * i);
            var id = date.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + (i % 10_000).ToString("X4", CultureInfo.InvariantCulture);
            var folder = Directory.CreateDirectory(Path.Combine(root, id)).FullName;
            var (raw, cleaned) = Texts(i);
            var json = new JsonObject
            {
                ["id"] = id, ["date"] = date.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                ["status"] = "done", ["duration"] = 42.5, ["rawText"] = raw, ["polishedText"] = cleaned,
                ["chunkTexts"] = new JsonObject { ["0"] = raw },
                ["timing"] = new JsonObject { ["transcription"] = 0.8, ["polish"] = 1.2, ["polishModel"] = "google/gemini-3.8-flash" },
            };
            File.WriteAllText(Path.Combine(folder, "session.json"), json.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        return root;
    }

    public static Record? Read(string folder)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<Record>(File.ReadAllBytes(Path.Combine(folder, "session.json")));
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            return null;
        }
    }
}

/// <summary>A test that only runs with OPENTYPELESS_PERF=1 (see <see cref="PerformanceTests"/>).</summary>
public sealed class PerformanceFactAttribute : FactAttribute
{
    public PerformanceFactAttribute()
    {
        if (!Performance.IsEnabled) Skip = "Performance budgets run with OPENTYPELESS_PERF=1 (scripts\\perf.ps1)";
    }
}

internal static class Performance
{
    public static bool IsEnabled => Environment.GetEnvironmentVariable("OPENTYPELESS_PERF") == "1";

    /// <summary>
    /// Runs <paramref name="work"/> a few times and checks the fastest run against <paramref name="budget"/> (ms):
    /// that's what the code costs, the slower runs are the machine (other jobs on a shared runner, JIT warm-up).
    /// </summary>
    public static void Measure(string name, double budget, Action work, int runs = 3) =>
        Check(name, Enumerable.Range(0, runs).Min(_ =>
        {
            CollectGarbage();
            return Time(work);
        }), budget);

    /// <summary>
    /// Starts a measurement from a collected heap, so the garbage an earlier test or run left behind (hundreds of MB of
    /// audio) isn't collected on this one's clock.
    /// </summary>
    public static void CollectGarbage()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    /// <summary>Records a timing (ms) for the summary (OPENTYPELESS_PERF_REPORT) and fails the test when it's over budget.</summary>
    public static void Check(string name, double milliseconds, double budget)
    {
        if (Environment.GetEnvironmentVariable("OPENTYPELESS_PERF_REPORT") is { Length: > 0 } path)
        {
            File.AppendAllText(path, string.Create(CultureInfo.InvariantCulture, $"{name}\t{milliseconds:F3}\t{budget:F0}\n"));
        }
        Assert.True(milliseconds <= budget, string.Create(CultureInfo.InvariantCulture, $"{name}: {milliseconds:F1} ms, budget {budget:F0} ms"));
    }

    /// <summary>Milliseconds <paramref name="work"/> takes.</summary>
    public static double Time(Action work)
    {
        var start = Stopwatch.GetTimestamp();
        work();
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    /// <summary>Speech-like audio: a tone that pauses for 0.4 s every 2 s, so the chunker finds a quiet spot to cut at.</summary>
    public static short[] Speech(int minutes)
    {
        var samples = new short[AudioFormat.SampleCount(minutes * 60)];
        int period = AudioFormat.SampleCount(2), pause = AudioFormat.SampleCount(0.4);
        for (var i = 0; i < samples.Length; i++) samples[i] = i % period < pause ? (short)0 : (short)(8000 * Math.Sin(i * 0.3));
        return samples;
    }
}
