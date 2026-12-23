using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// Slot 1 held and let go of, as the app's session runs it (WO-124's automation case, the same on macOS): the recording is
/// the mode's, its request carries the instruction in the system message, and the answer is what goes in. With the provider
/// failing, the ordinary clean-up is what goes in instead.
/// </summary>
public class CustomModeRunTests
{
    private const string Instruction = "Turn what I said into a reply email.";
    private const string Transcript = "tell sam the meeting moved to thursday";

    /// <summary>A fake clean-up provider that keeps each request's system message, and answers or fails.</summary>
    private sealed class Server : HttpMessageHandler
    {
        public string Text { get; set; } = "ok";
        public bool Fails { get; set; }
        private readonly List<string> _system = new();

        public List<string> SystemMessages
        {
            get { lock (_system) return _system.ToList(); }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            var messages = JsonNode.Parse(body)?["messages"]?.AsArray();
            var system = messages?.FirstOrDefault(m => (string?)m?["role"] == "system");
            lock (_system) _system.Add((string?)system?["content"] ?? "");
            var data = Fails
                ? """{"error":{"message":"upstream down"}}"""
                : "data: {\"choices\":[{\"delta\":{\"content\":" + JsonSerializer.Serialize(Text) + "},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";
            return new HttpResponseMessage(Fails ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Encoding.UTF8.GetBytes(data)),
                RequestMessage = request,
            };
        }

        public PolishRoute Route(string? instruction = null) =>
            new(new ApiClient(ProviderEndpoint.OpenRouter("k"), new HttpClient(this, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan }),
                new PolishOptions("m", CustomInstruction: instruction));
    }

    /// <summary>The session's part: slot 1's key down, the recording begun as the mode's, its release ending it.</summary>
    private static void HoldSlotOne()
    {
        var session = new DictationSession();
        Assert.Equal(["startRecording"], session.ModeDown(1).Select(e => e.Name));
        session.Began(10);
        Assert.Equal(RecordingMode.Custom, session.Mode);
        Assert.Equal(1, session.CustomSlot);
        Assert.Empty(session.ModeUp(2));
        Assert.Equal(["finishRecording"], session.ModeUp(1).Select(e => e.Name));
    }

    [Fact]
    public async Task SlotOneSendsTheInstructionAndItsAnswerGoesIn()
    {
        HoldSlotOne();
        var server = new Server { Text = "Hi Sam, the meeting has moved to Thursday." };
        var outcome = await CustomModes.Run(Transcript, server.Route(Instruction), null);
        Assert.Equal("Hi Sam, the meeting has moved to Thursday.", outcome.Text);
        Assert.Empty(outcome.Fallbacks);
        Assert.Single(outcome.Parts);
        var system = Assert.Single(server.SystemMessages);
        Assert.Contains($"<instruction>\n{Instruction}\n</instruction>", system);
    }

    /// <summary>WO-205: what isn't part of the answer comes off, and what may be wrong with it is said beside it.</summary>
    [Fact]
    public async Task TheAnswerIsLookedAtBeforeItGoesIn()
    {
        var server = new Server { Text = "```\nHi Sam, the meeting has moved.\n```" };
        var primary = server.Route(Instruction);
        var outcome = await CustomModes.Run("tell sam the meeting moved to 4:30", primary, null, starred: ["Sam"]);
        Assert.Equal("Hi Sam, the meeting has moved.", outcome.Text);
        Assert.Equal(ModeFault.Number, outcome.Fault);
        outcome = await CustomModes.Run("tell priya the meeting moved", primary, null, starred: ["Priya"]);
        Assert.Equal(ModeFault.Word, outcome.Fault);
        outcome = await CustomModes.Run("tell sam the meeting moved", primary, null, starred: ["Priya"]);
        Assert.Null(outcome.Fault);
        // What the app's preferences ask for counts as the instruction's.
        primary = primary with { Options = primary.Options with { CustomAppPreferences = "Put it in a code block." } };
        outcome = await CustomModes.Run("tell sam the meeting moved", primary, null);
        Assert.StartsWith("```", outcome.Text);
        // Nothing but our own tags is no answer.
        server.Text = "<transcript></transcript>";
        outcome = await CustomModes.Run("tell sam the meeting moved", primary, null);
        Assert.Equal(PolishFallback.Failed, Assert.Single(outcome.Fallbacks).Fallback);
        Assert.Null(outcome.Fault);
    }

    [Fact]
    public async Task FailingProviderFallsBackToTheCleanUp()
    {
        HoldSlotOne();
        var server = new Server { Fails = true };
        await Assert.ThrowsAnyAsync<Exception>(() => CustomModes.Run(Transcript, server.Route(Instruction), null));
        // The app then sends the ordinary clean-up, without the instruction, and inserts it.
        server.Fails = false;
        server.Text = "Tell Sam the meeting moved to Thursday.";
        var cleanUp = await SegmentedPolish.Run(Transcript, server.Route(), null);
        Assert.Equal("Tell Sam the meeting moved to Thursday.", cleanUp.Text);
        Assert.DoesNotContain("<instruction>", server.SystemMessages.Last());
    }

    // MARK: - A mode's own model, the backup and a stopped redo (WO-165, WO-167)

    private static readonly CustomMode Own = new("notes", "Meeting notes", Instruction, Model: "own", ModelProvider: "openrouter");
    private static readonly CustomMode Plain = Own with { Model = null, ModelProvider = null };

    /// <summary>What the mode's request is, as the session makes it from the clean-up's routes.</summary>
    private static Task<SegmentedPolishResult> RunMode(CustomMode mode, MockChatServer server, double? deadline = null, Action<string>? onPartial = null)
    {
        var (primary, backup) = CustomModes.Routes(server.Route("clean"), server.Route("backup"), mode);
        return CustomModes.Run(Transcript, primary, backup, onPartial, deadline: deadline);
    }

    /// <summary>The mode's own model takes 2 s to its first token: its answer goes in, and the backup is never asked.</summary>
    [Fact]
    [Trait("Category", "Timing")]
    public async Task AModesOwnModelIsWaitedFor()
    {
        var server = new MockChatServer(new() { ["own"] = new(Delay: 2, Text: "Notes: Thursday."), ["backup"] = new(Text: "B") });
        var outcome = await RunMode(Own, server);
        Assert.Equal("Notes: Thursday.", outcome.Text);
        Assert.Equal(["own"], server.Requested);
        Assert.Equal(["own"], outcome.Billed.Select(b => b.Model));
        Assert.Null(new ModeBackupNotices().Notice(Own, ProviderId.OpenRouter, outcome));
    }

    /// <summary>
    /// The mode's own model fails: the backup answers at once, and the primary is asked once. A provider doesn't bill a
    /// request it refused, so only the answer is counted.
    /// </summary>
    [Theory]
    [InlineData(500)]
    [InlineData(404)]
    public async Task TheBackupAnswersWhenTheModesOwnModelFails(int status)
    {
        var server = new MockChatServer(new() { ["own"] = new(Status: status), ["backup"] = new(Text: "Notes: Thursday.") });
        var outcome = await RunMode(Own, server);
        Assert.Equal("Notes: Thursday.", outcome.Text);
        Assert.Equal(["own", "backup"], server.Requested);
        Assert.Equal(["backup"], outcome.Billed.Select(b => b.Model));
        // Said once a mode, for as long as the app runs.
        var notices = new ModeBackupNotices();
        Assert.Contains("Meeting notes", notices.Notice(Own, ProviderId.OpenRouter, outcome));
        Assert.Null(notices.Notice(Own, ProviderId.OpenRouter, outcome));
        Assert.NotNull(notices.Notice(Own with { Id = "other" }, ProviderId.OpenRouter, outcome));
        // Not for a mode on the clean-up's model, nor one whose model is another provider's.
        Assert.Null(new ModeBackupNotices().Notice(Plain, ProviderId.OpenRouter, outcome));
        Assert.Null(new ModeBackupNotices().Notice(Own, ProviderId.OpenAI, outcome));
    }

    /// <summary>The mode's own model misses its first-token deadline: the backup answers, and the primary, which read the prompt, is counted once.</summary>
    [Fact]
    [Trait("Category", "Timing")]
    public async Task TheBackupAnswersWhenTheModesOwnModelMissesItsDeadline()
    {
        var server = new MockChatServer(new() { ["own"] = new(Delay: 60), ["backup"] = new(Text: "Notes: Thursday.") });
        var outcome = await RunMode(Own, server, deadline: 1);
        Assert.Equal("Notes: Thursday.", outcome.Text);
        Assert.Equal(["own", "backup"], server.Requested);
        Assert.Equal(["backup", "own"], outcome.Billed.Select(b => b.Model));
        var missed = outcome.Billed[1].Usage;
        Assert.True(missed is { Estimated: true, InputTokens: > 100 });
        Assert.NotNull(new ModeBackupNotices().Notice(Own, ProviderId.OpenRouter, outcome));
    }

    /// <summary>
    /// WO-177: the mode's own model breaks off after two tokens: the backup answers, its text only, from its start; the own
    /// model isn't asked again, and both are billed, the broken one as a cancelled one is.
    /// </summary>
    [Fact]
    public async Task TheBackupAnswersWhenTheModesOwnModelBreaksOff()
    {
        var server = new MockChatServer(new() { ["own"] = new(Text: "Half", Breaks: true), ["backup"] = new(Text: "Notes: Thursday.") });
        var partials = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var outcome = await RunMode(Own, server, onPartial: partials.Enqueue);
        Assert.Equal("Notes: Thursday.", outcome.Text);
        Assert.Equal(["own", "backup"], server.Requested);
        Assert.Equal(["backup", "own"], outcome.Billed.Select(b => b.Model));
        Assert.True(outcome.Billed[^1].Usage?.Estimated);
        Assert.True(outcome.Billed[^1].Usage?.OutputTokens > 0);
        // What was shown: the broken stream's text, nothing, then the backup's.
        Assert.StartsWith("Half", partials.First());
        Assert.Equal(["", "Notes: Thursday."], partials.TakeLast(2));
        Assert.Contains("ran on the backup model", InEnglish(() => new ModeBackupNotices().Notice(Own, ProviderId.OpenRouter, outcome))!);
    }

    private static string? InEnglish(Func<string?> say)
    {
        var ui = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            return say();
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = ui;
        }
    }

    /// <summary>WO-177: without a backup the own model is asked a second time, as after any dropped connection, and the error is thrown.</summary>
    [Fact]
    public async Task WithoutABackupAModelThatBreaksOffIsAnError()
    {
        var server = new MockChatServer(new() { ["own"] = new(Text: "Half", Breaks: true) });
        var (primary, _) = CustomModes.Routes(server.Route("clean"), null, Own);
        var error = await Assert.ThrowsAnyAsync<Exception>(() => CustomModes.Run(Transcript, primary, null));
        Assert.False(ApiException.From(error).IsCancelled);
        Assert.Equal(["own", "own"], server.Requested);
    }

    /// <summary>A break in a race is as before (WO-177 leaves it): the round is given up and asked again, on the same routes.</summary>
    [Fact]
    public async Task ABreakInARaceGivesTheRoundUp()
    {
        var server = new MockChatServer(new() { ["primary"] = new(Text: "Half", Breaks: true), ["backup"] = new(Text: "B") });
        await Assert.ThrowsAnyAsync<Exception>(() => HedgedPolish.Run("x", server.Route("primary"), server.Route("backup"), hedgeDelay: 5));
        Assert.Equal(["primary"], server.Requested);
    }

    /// <summary>WO-177: stopped while the backup is out, a run bills the request that broke off as well as the backup's.</summary>
    [Fact]
    public async Task AStoppedRunBillsTheRequestThatBrokeOff()
    {
        var server = new MockChatServer(new() { ["own"] = new(Text: "Half", Breaks: true), ["backup"] = new(Delay: 600) });
        var (primary, backup) = CustomModes.Routes(server.Route("clean"), server.Route("backup"), Own);
        using var cancel = new CancellationTokenSource();
        var meter = new RequestMeter();
        var running = CustomModes.Run(Transcript, primary, backup, cancellationToken: cancel.Token, meter: meter);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (server.Requested.Count < 2 && clock.Elapsed.TotalSeconds < 20) await Task.Delay(5);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<Exception>(() => running);
        Assert.Equal(["own", "backup"], meter.Billed.Select(b => b.Model));
    }

    /// <summary>
    /// A mode on the clean-up's model, a short transcript, and a primary that takes 8 s: the backup joins it, after the
    /// clean-up's delay and well before the primary's answer (WO-177: the order and the answer, not how fast a busy runner is).
    /// </summary>
    [Fact]
    [Trait("Category", "Timing")]
    public async Task AModeWithoutItsOwnModelRacesTheBackup()
    {
        var server = new MockChatServer(new() { ["clean"] = new(Delay: 8, Text: "A"), ["backup"] = new(Delay: 0.1, Text: "B") });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var outcome = await RunMode(Plain, server);
        Assert.Equal(["clean", "backup"], server.Requested);
        Assert.InRange(clock.Elapsed.TotalSeconds, 0.5, 7.9);
        Assert.Equal("B", outcome.Text);
        Assert.Null(new ModeBackupNotices().Notice(Plain, ProviderId.OpenRouter, outcome));
    }

    /// <summary>
    /// WO-167: a redo whose model never answers is stopped; the next one starts at once and ends well, and what the first
    /// one's requests are billed at is known.
    /// </summary>
    [Fact]
    [Trait("Category", "Timing")]
    public async Task AStoppedRedoLetsTheNextOneRun()
    {
        var server = new MockChatServer(new() { ["own"] = new(Delay: 600), ["clean"] = new(Text: "Tell Sam the meeting moved to Thursday.") });
        var runs = new RedoRuns();
        var meter = new RequestMeter();
        var (primary, backup) = CustomModes.Routes(server.Route("clean"), server.Route("backup"), Own);
        using var cancel = new CancellationTokenSource();
        var first = runs.Start()!.Value;
        var stuck = CustomModes.Run(Transcript, primary, backup, cancellationToken: cancel.Token, meter: meter);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (server.Requested.Count == 0 && clock.Elapsed.TotalSeconds < 10) await Task.Delay(5);
        // Esc: the redo is over before its request has wound down.
        Assert.True(runs.Stop());
        cancel.Cancel();
        var second = runs.Start();
        Assert.NotNull(second);
        var outcome = await SegmentedPolish.Run(Transcript, server.Route("clean"), null);
        Assert.Equal("Tell Sam the meeting moved to Thursday.", outcome.Text);
        Assert.True(runs.End(second!.Value));
        var error = await Assert.ThrowsAnyAsync<Exception>(() => stuck);
        Assert.True(ApiException.From(error).IsCancelled);
        Assert.False(runs.End(first));
        Assert.Equal(["own", "clean"], server.Requested);
        var billed = Assert.Single(meter.Billed);
        Assert.Equal("own", billed.Model);
        Assert.True(billed.Usage is { Estimated: true });
    }

    // MARK: - A trial (WO-178)

    private static Task<TrialOutcome> Try(CustomMode mode, MockChatServer server, List<string[]> counted, CancellationToken token = default)
    {
        var (primary, backup) = CustomModes.Routes(server.Route("clean"), server.Route("backup"), mode);
        return Trial.Run(billed =>
                         {
                             counted.Add(billed.Select(b => b.Model).ToArray());
                             return 0.25;
                         },
                         (meter, stop) => CustomModes.Run(Transcript, primary, backup, null, stop, meter: meter), token);
    }

    /// <summary>A trial of a mode asks as a dictation does, hands its text back with the model that answered, and its request is counted once.</summary>
    [Fact]
    public async Task ATrialAnswersAndIsCounted()
    {
        var server = new MockChatServer(new() { ["own"] = new(Text: "Notes: Thursday.") });
        var counted = new List<string[]>();
        var answer = Assert.IsType<TrialOutcome.Answered>(await Try(Own, server, counted));
        Assert.Equal(("Notes: Thursday.", "own", ProviderId.OpenRouter, false), (answer.Text, answer.Model, answer.Provider, answer.IsPartial));
        Assert.Equal(0.25, answer.Cost);
        Assert.True(answer.Seconds >= 0);
        Assert.Equal(["own"], server.Requested);
        Assert.Equal(["own"], Assert.Single(counted));
    }

    /// <summary>The backup's answer says it's the backup's; with both failing the trial says why, in the error's own words.</summary>
    [Fact]
    public async Task ATrialNamesTheBackupAndSaysWhatFailed()
    {
        var counted = new List<string[]>();
        var answered = await Try(Own, new MockChatServer(new() { ["own"] = new(Status: 404), ["backup"] = new(Text: "Notes.") }), counted);
        Assert.Equal("backup", Assert.IsType<TrialOutcome.Answered>(answered).Model);
        var failed = await Try(Own, new MockChatServer(new() { ["own"] = new(Status: 404), ["backup"] = new(Status: 404) }), counted);
        Assert.Contains("upstream down", Assert.IsType<TrialOutcome.Failed>(failed).Reason);
        Assert.Equal([["backup"], []], counted);
    }

    /// <summary>Stopped, a trial hands nothing back, and what its request may have cost is counted, as a stopped redo's.</summary>
    [Fact]
    public async Task AStoppedTrialIsCounted()
    {
        var server = new MockChatServer(new() { ["own"] = new(Delay: 600) });
        var counted = new List<string[]>();
        using var cancel = new CancellationTokenSource();
        var running = Try(Own, server, counted, cancel.Token);
        while (server.Requested.Count == 0) await Task.Delay(5);
        cancel.Cancel();
        Assert.IsType<TrialOutcome.Stopped>(await running);
        Assert.Equal(["own"], Assert.Single(counted));
    }
}
