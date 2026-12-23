using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// The dictation key in an app whose profile has a mode (WO-135), and a past dictation redone as a mode (WO-136), as the
/// apps' sessions run them, the same on macOS: the mode found, its instruction in the request's system message, and its
/// answer the text. With the mode deleted, the ordinary clean-up runs.
/// </summary>
public class ProfileModeRunTests
{
    private static readonly CustomMode Email = new("snapshot-mode-email", "Email reply", "Turn what I said into a reply email.");
    private const string Transcript = "tell sam the meeting moved to thursday";
    private static readonly AppProfile Outlook = new() { Id = "P1", App = "olk.exe", Name = "Outlook", ModeId = "snapshot-mode-email" };

    /// <summary>A fake clean-up provider that keeps each request's system message, and answers.</summary>
    private sealed class Server : HttpMessageHandler
    {
        public string Text { get; set; } = "ok";
        /// <summary>The answer's finish reason: "length" says it was cut off (WO-149).</summary>
        public string FinishReason { get; set; } = "stop";
        /// <summary>How long it waits before it answers at all: a model slow to its first token (WO-158).</summary>
        public TimeSpan Delay { get; set; } = TimeSpan.Zero;
        private readonly List<string> _system = new();
        private readonly List<string> _models = new();
        private int _failures;

        /// <summary>How many requests from now on are refused (a 401, which isn't asked again) before it answers (WO-148).</summary>
        public int Failures
        {
            set { lock (_system) _failures = value; }
        }

        public List<string> SystemMessages
        {
            get { lock (_system) return _system.ToList(); }
        }

        /// <summary>Each request's "model" (WO-161).</summary>
        public List<string> Models
        {
            get { lock (_system) return _models.ToList(); }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            var json = JsonNode.Parse(body);
            var messages = json?["messages"]?.AsArray();
            var system = messages?.FirstOrDefault(m => (string?)m?["role"] == "system");
            var refused = false;
            lock (_system)
            {
                _system.Add((string?)system?["content"] ?? "");
                _models.Add((string?)json?["model"] ?? "");
                if (_failures > 0)
                {
                    _failures--;
                    refused = true;
                }
            }
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, cancellationToken);
            if (refused)
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized)
                {
                    Content = new ByteArrayContent(Encoding.UTF8.GetBytes("{\"error\":{\"message\":\"refused\"}}")), RequestMessage = request,
                };
            }
            var data = "data: {\"choices\":[{\"delta\":{\"content\":" + JsonSerializer.Serialize(Text) + "},\"finish_reason\":"
                       + JsonSerializer.Serialize(FinishReason) + "}]}\n\ndata: [DONE]\n\n";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(data)), RequestMessage = request };
        }

        public PolishRoute Route(string? instruction = null) =>
            new(new ApiClient(ProviderEndpoint.OpenRouter("k"), new HttpClient(this, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan }),
                new PolishOptions("m", CustomInstruction: instruction));
    }

    /// <summary>The dictation key held in Outlook and let go of: a plain dictation, as the session sees it.</summary>
    private static void HoldDictationKey()
    {
        var session = new DictationSession();
        Assert.Equal(["startRecording"], session.HotkeyDown().Select(e => e.Name));
        session.Began(10);
        Assert.Equal(RecordingMode.Dictation, session.Mode);
        Assert.Equal(["finishRecording"], session.HotkeyUp(12).Select(e => e.Name));
    }

    private static (DictationSettings Dictation, CustomMode? Mode) SettingsIn(string app, IReadOnlyList<CustomMode> modes)
    {
        var dictation = new DictationSettings(true, false, "", "").Applying(AppProfile.Matching(app, [Outlook]), app);
        return (dictation, dictation.CustomModeIn(modes));
    }

    [Fact]
    public async Task TheDictationKeyInOutlookRunsItsMode()
    {
        HoldDictationKey();
        var (dictation, mode) = SettingsIn("OLK.EXE", [Email]);
        Assert.Equal("Outlook", dictation.ProfileName);
        Assert.NotNull(mode);
        var server = new Server { Text = "Hi Sam, the meeting has moved to Thursday." };
        var outcome = await CustomModes.Run(Transcript, server.Route(mode!.Instruction), null);
        Assert.Equal("Hi Sam, the meeting has moved to Thursday.", outcome.Text);
        Assert.Empty(outcome.Fallbacks);
        var system = Assert.Single(server.SystemMessages);
        Assert.Contains($"<instruction>\n{Email.Instruction}\n</instruction>", system);
    }

    [Fact]
    public async Task AnotherAppAndADeletedModeRunTheCleanUp()
    {
        HoldDictationKey();
        Assert.Null(SettingsIn("notepad.exe", [Email]).Mode);
        Assert.Null(SettingsIn("olk.exe", [Email with { IsOn = false }]).Mode);
        var (dictation, mode) = SettingsIn("olk.exe", []);
        Assert.Null(mode);
        Assert.Equal("P1", dictation.ProfileId);
        var server = new Server { Text = "Tell Sam the meeting moved to Thursday." };
        var cleanUp = await SegmentedPolish.Run(Transcript, server.Route(), null);
        Assert.Equal("Tell Sam the meeting moved to Thursday.", cleanUp.Text);
        Assert.All(server.SystemMessages, s => Assert.DoesNotContain("<instruction>", s));
    }

    /// <summary>
    /// WO-144: a mode's request started while the speaker paused and the one release would send go through
    /// <see cref="CustomModes.Route"/> alike, so the one taken over sends the system message release would have. (After
    /// WO-141's merge the app's preferences ride on the same route, and this covers them too.)
    /// </summary>
    [Fact]
    public async Task TheRequestStartedAtThePauseIsTheOneReleaseSends()
    {
        var server = new Server { Text = "Hi Sam, the meeting has moved to Thursday." };
        var plain = server.Route();
        var speculated = await CustomModes.Run(Transcript, CustomModes.Route(plain, Email.Instruction), null);
        var released = await CustomModes.Run(Transcript, CustomModes.Route(plain, Email.Instruction), null);
        Assert.Equal(speculated.Text, released.Text);
        var messages = server.SystemMessages;
        Assert.Equal(2, messages.Count);
        Assert.Equal(messages[0], messages[1]);
        Assert.Contains($"<instruction>\n{Email.Instruction}\n</instruction>", messages[0]);
        // Taken over only for the same transcript, mode and instruction (see custom-mode-cases.json "speculation").
        var at = new ModeSpeculation(Transcript, Email.Id, Email.Instruction);
        Assert.True(ModeSpeculation.Reuses(at, at with { }));
        Assert.False(ModeSpeculation.Reuses(at, at with { Transcript = Transcript + " and friday" }));
    }

    /// <summary>
    /// WO-148: the mode's request started at the pause failed (a 401 here, as a first-token timeout or a 429 would): release
    /// doesn't take it over, though the transcript, mode and instruction are the same, and sends the mode again. The mode
    /// is sent twice, and the text is the second answer.
    /// </summary>
    [Fact]
    public async Task AnErroredRequestAheadIsSentAgain()
    {
        var server = new Server { Text = "Hi Sam, the meeting has moved to Thursday.", Failures = 1 };
        var route = CustomModes.Route(server.Route(), Email.Instruction);
        var at = new ModeSpeculation(Transcript, Email.Id, Email.Instruction);
        var speculated = CustomModes.Run(Transcript, route, null);
        await Assert.ThrowsAnyAsync<Exception>(() => speculated);
        var state = ModeSpeculation.StateOf(speculated);
        Assert.Equal(SpeculationState.Errored, state);
        Assert.True(ModeSpeculation.Reuses(at, at with { }));
        Assert.False(ModeSpeculation.Adopts(at, at with { }, state));
        var released = await CustomModes.Run(Transcript, route, null);
        Assert.Equal("Hi Sam, the meeting has moved to Thursday.", released.Text);
        var messages = server.SystemMessages;
        Assert.Equal(2, messages.Count);
        Assert.Equal(messages[0], messages[1]);
        // Still out, or answered: taken over. A cancel isn't an error, but isn't taken over either.
        Assert.Equal(SpeculationState.Running, ModeSpeculation.StateOf(new TaskCompletionSource<SegmentedPolishResult>().Task));
        Assert.Equal(SpeculationState.Answered, ModeSpeculation.StateOf(Task.FromResult(released)));
        Assert.Equal(SpeculationState.Cancelled, ModeSpeculation.StateOf(Task.FromCanceled<SegmentedPolishResult>(new CancellationToken(true))));
        Assert.Equal(SpeculationState.Cancelled, ModeSpeculation.StateOf(Task.FromException<SegmentedPolishResult>(ApiException.Cancelled())));
        Assert.True(ModeSpeculation.Adopts(at, at with { }, SpeculationState.Answered));
    }

    /// <summary>
    /// WO-155: four pauses on four transcripts start three requests ahead of time, as the session counts them for a
    /// dictation; the request at release is sent as usual.
    /// </summary>
    [Fact]
    public async Task FourPausesOnFourTranscriptsStartThreeRequests()
    {
        var server = new Server { Text = "Hi Sam, the meeting has moved to Thursday." };
        var route = CustomModes.Route(server.Route(), Email.Instruction);
        var started = 0;
        foreach (var heard in new[] { "tell sam", "tell sam the meeting", "tell sam the meeting moved", Transcript })
        {
            if (!CustomModes.Speculates(null, started)) continue;
            started++;
            await CustomModes.Run(heard, route, null);
        }
        Assert.Equal(CustomModes.SpeculationLimit, started);
        Assert.Equal(3, server.SystemMessages.Count);
        await CustomModes.Run(Transcript, route, null);
        Assert.Equal(4, server.SystemMessages.Count);
    }

    /// <summary>
    /// WO-152: a mode with the clipboard as its context sends it once, in its block after the instruction; a source the
    /// mode doesn't have is never used, and a selection that couldn't be read still runs the mode, without a context.
    /// </summary>
    [Fact]
    public async Task AModeWithClipboardContextSendsItOnce()
    {
        const string clipboard = "Hi Sam, can we move the meeting to Friday at 10?";
        var server = new Server { Text = "Yes, Friday at 10 works." };
        var copying = Email with { Context = ModeContext.Clipboard };
        var context = CustomModes.ContextText(copying, "a selection it doesn't take", clipboard);
        Assert.Equal(clipboard, context);
        await CustomModes.Run(Transcript, CustomModes.Route(server.Route(), copying.Instruction, "", context), null);
        var system = Assert.Single(server.SystemMessages);
        Assert.Equal(2, system.Split(clipboard).Length);
        Assert.True(system.IndexOf("</instruction>", StringComparison.Ordinal) < system.IndexOf("<context>", StringComparison.Ordinal));
        Assert.DoesNotContain("a selection it doesn't take", system);
        // Without a context turned on, neither is used.
        Assert.Equal("", CustomModes.ContextText(Email, "selected", clipboard));
        // The selection couldn't be read: the mode runs, its prompt as without one.
        var selecting = Email with { Context = ModeContext.Selection };
        var none = CustomModes.ContextText(selecting, null, clipboard);
        Assert.Equal("", none);
        var answer = await CustomModes.Run(Transcript, CustomModes.Route(server.Route(), selecting.Instruction, "", none), null);
        Assert.Equal("Yes, Friday at 10 works.", answer.Text);
        Assert.Equal(CustomModePrompt.SystemPrompt(Email.Instruction, []), server.SystemMessages[1]);
    }

    /// <summary>
    /// WO-141 at the merge: the app's own preferences ride on <see cref="CustomModes.Route"/>, after the instruction, and
    /// a profile with none sends the system message it sent before.
    /// </summary>
    [Fact]
    public async Task TheAppsPreferencesGoWithItsMode()
    {
        var server = new Server { Text = "Hi Sam, the meeting has moved to Thursday." };
        await CustomModes.Run(Transcript, CustomModes.Route(server.Route(), Email.Instruction, "Sign off with Best, Dana"), null);
        await CustomModes.Run(Transcript, CustomModes.Route(server.Route(), Email.Instruction, ""), null);
        var messages = server.SystemMessages;
        Assert.Equal(2, messages.Count);
        Assert.Contains("<app_preferences>", messages[0]);
        Assert.Contains("Sign off with Best, Dana", messages[0]);
        Assert.True(messages[0].IndexOf("</instruction>", StringComparison.Ordinal)
                    < messages[0].IndexOf("<app_preferences>", StringComparison.Ordinal));
        Assert.DoesNotContain("<app_preferences>", messages[1]);
    }

    /// <summary>
    /// WO-145: a transcribed file's record redone as slot 1's mode sends the instruction once, its text is the answer, and
    /// its transcript stays as it was.
    /// </summary>
    [Fact]
    public async Task AFileRedoneAsSlotOnesMode()
    {
        var transcript = string.Join(" ", Enumerable.Repeat(Transcript, 200));
        Assert.True(CustomModes.FitsFile(transcript));
        RedoChoice choice = new RedoChoice.Mode(Email.Id);
        var mode = choice.CustomModeIn([Email]);
        Assert.NotNull(mode);
        var server = new Server { Text = "Notes: the meeting moved to Thursday." };
        var outcome = await CustomModes.Run(transcript, CustomModes.Route(server.Route(), mode!.Instruction), null);
        Assert.Equal("Notes: the meeting moved to Thursday.", outcome.Text);
        Assert.Contains("<instruction>", Assert.Single(server.SystemMessages));
        Assert.Equal(transcript, Assert.Single(outcome.Parts).Transcript);
        // The text it had goes in as a version (WO-142).
        var versions = RedoVersions.Push(new EarlierVersion { Text = "Tell Sam the meeting moved.", Label = "Clean-up · Standard" }, [], outcome.Text);
        Assert.Equal("Tell Sam the meeting moved.", Assert.Single(versions).Text);
        // Past the limit, the menu says why and nothing runs.
        Assert.False(CustomModes.FitsFile(new string('x', CustomModes.FileTranscriptLimit + 1)));
    }

    /// <summary>
    /// WO-149: a file redone as a mode whose answer is cut off: nothing goes in, the record stays as it was, and the redo
    /// says the answer was too long for one request, not just that the mode couldn't run.
    /// </summary>
    [Fact]
    public async Task AFileWhoseAnswerIsCutOffSaysWhy()
    {
        var transcript = string.Join(" ", Enumerable.Repeat(Transcript, 200));
        Assert.True(CustomModes.FitsFile(transcript));
        var server = new Server { Text = "Hi Sam, the meeting has", FinishReason = "length" };
        var outcome = await CustomModes.Run(transcript, CustomModes.Route(server.Route(), Email.Instruction), null);
        Assert.Equal("", outcome.Text);
        var part = Assert.Single(outcome.Parts);
        Assert.Equal(PolishFallback.Truncated, part.Fallback);
        // RunRedo's test for "nothing goes in": the record is left as it was.
        Assert.True(outcome.Fallbacks.Count >= outcome.Parts.Count);
        var message = CustomModes.RedoFailure(Email.Name, true, part.Fallback);
        Assert.Contains(Email.Name, message);
        Assert.NotEqual(CustomModes.RedoFailure(Email.Name, false, part.Fallback), message);
        Assert.Equal(CustomModes.RedoFailure(Email.Name, false, part.Fallback), CustomModes.RedoFailure(Email.Name, true, PolishFallback.Failed));
    }

    /// <summary>
    /// WO-157: a mode that takes the selection, in an app where it comes in only after the key is let go of (the Ctrl+C
    /// fallback): the two pauses before it's in start no request ahead of time, and don't count toward the limit; the pause
    /// after it's in starts one, with the selection, and release takes it over. The mode is sent once in all.
    /// </summary>
    [Fact]
    public async Task ASelectionThatComesLateStartsNoRequestAhead()
    {
        const string selection = "Hi Sam, can we move the meeting to Friday at 10?";
        var server = new Server { Text = "Yes, Friday at 10 works." };
        var selecting = Email with { Context = ModeContext.Selection };
        var started = 0;
        (ModeSpeculation Key, SegmentedPolishResult Answer)? ahead = null;
        // What the session has as each pause comes: the selection's read not done, not done, then done with the text.
        var pauses = new (string Heard, string? Read, bool Done)[]
        {
            ("tell sam", null, false),
            ("tell sam the meeting", null, false),
            (Transcript, selection, true),
        };
        foreach (var pause in pauses)
        {
            if (!CustomModes.Speculates(null, started, pause.Done)) continue;
            started++;
            var context = CustomModes.ContextText(selecting, pause.Read, null);
            var key = new ModeSpeculation(pause.Heard, selecting.Id, selecting.Instruction, Context: context);
            var answer = await CustomModes.Run(pause.Heard, CustomModes.Route(server.Route(), selecting.Instruction, "", context), null);
            ahead = (key, answer);
        }
        Assert.Equal(1, started);
        // Release: the same transcript and the selection, so the one out is taken over and nothing more is sent.
        var released = new ModeSpeculation(Transcript, selecting.Id, selecting.Instruction,
                                           Context: CustomModes.ContextText(selecting, selection, null));
        Assert.NotNull(ahead);
        Assert.True(ModeSpeculation.Adopts(ahead!.Value.Key, released, SpeculationState.Answered));
        Assert.Equal("Yes, Friday at 10 works.", ahead.Value.Answer.Text);
        var system = Assert.Single(server.SystemMessages);
        Assert.Equal(2, system.Split(selection).Length);
    }

    /// <summary>
    /// WO-158: a mode on a long transcript is still answered after an 11-s wait for its first token (its deadline is 15 s
    /// by <see cref="CustomModes.FirstTokenTimeout"/>), while the same request with the clean-up's 10-s deadline times out.
    /// Both run at once, so the test takes about 11 s.
    /// </summary>
    [Fact]
    [Trait("Category", "Timing")]
    public async Task ALongTranscriptsModeWaitsLongerForItsFirstToken()
    {
        var transcript = string.Join(" ", Enumerable.Repeat(Transcript, 600));
        Assert.Equal(15, CustomModes.FirstTokenTimeout(transcript));
        var server = new Server { Text = "Notes: the meeting moved to Thursday.", Delay = TimeSpan.FromSeconds(11) };
        var route = CustomModes.Route(server.Route(), Email.Instruction);
        var mode = CustomModes.Run(transcript, route, null);
        var cleanUpDeadline = HedgedPolish.Run(transcript, route, null, totalTimeout: CustomModes.TotalTimeout(transcript));
        var error = await Assert.ThrowsAnyAsync<Exception>(() => cleanUpDeadline);
        Assert.True(ApiException.From(error).IsTimeout, error.Message);
        var outcome = await mode;
        Assert.Equal("Notes: the meeting moved to Thursday.", outcome.Text);
    }

    /// <summary>WO-161: a mode with its own model asks for it on its request; one without asks for the clean-up's model.</summary>
    [Fact]
    public async Task AModesOwnModelIsTheOneSent()
    {
        var server = new Server { Text = "Hi Sam, the meeting has moved to Thursday." };
        var big = Email with { Model = "big" };
        var own = CustomModes.Routes(server.Route(), null, big);
        await CustomModes.Run(Transcript, own.Primary, own.Backup);
        var plain = CustomModes.Routes(server.Route(), null, Email);
        await CustomModes.Run(Transcript, plain.Primary, plain.Backup);
        Assert.Equal(["big", "m"], server.Models);
        // The ahead-of-time key holds it: a request started with another model isn't taken over.
        var at = new ModeSpeculation(Transcript, big.Id, big.Instruction, Model: "big");
        Assert.False(ModeSpeculation.Reuses(at, at with { Model = "" }));
    }

    /// <summary>
    /// WO-166: the mode's model was chosen from another provider than the clean-up's now: the request carries the
    /// clean-up's model and nothing fails; switched back, the mode's own model again.
    /// </summary>
    [Fact]
    public async Task AfterAProviderSwitchAModeAsksForTheCleanUpsModel()
    {
        var server = new Server { Text = "Hi Sam, the meeting has moved to Thursday." };
        var elsewhere = Email with { Model = "gpt-5-mini", ModelProvider = "openai" };
        var switched = CustomModes.Routes(server.Route(), null, elsewhere);
        Assert.False(switched.Primary.Options.CustomOwnModel);
        var outcome = await CustomModes.Run(Transcript, switched.Primary, switched.Backup);
        Assert.Equal("Hi Sam, the meeting has moved to Thursday.", outcome.Text);
        Assert.Empty(outcome.Fallbacks);
        Assert.Contains(Email.Instruction, Assert.Single(server.SystemMessages));
        Assert.Equal(["m"], server.Models);
        var here = CustomModes.Routes(server.Route(), null, elsewhere with { ModelProvider = "openrouter" });
        await CustomModes.Run(Transcript, here.Primary, here.Backup);
        Assert.Equal(["m", "gpt-5-mini"], server.Models);
    }

    /// <summary>
    /// WO-142: redone twice (a clean-up again, then as a mode), the dictation's original output is still the second
    /// version, and Use this version puts it back, with the mode's text kept in its place.
    /// </summary>
    [Fact]
    public void RedoTwiceAndUseTheOriginal()
    {
        var versions = new List<EarlierVersion>();
        var current = new EarlierVersion { Text = "Tell Sam the meeting moved to Thursday.", Label = "Clean-up · Standard", PolishedText = "Tell Sam the meeting moved to Thursday." };
        var original = current;
        // Clean up again, polished.
        var polished = new EarlierVersion { Text = "Please tell Sam that the meeting has moved to Thursday.", Label = "Clean-up · Polished" };
        versions = RedoVersions.Push(current, versions, polished.Text);
        current = polished;
        // Then as a mode.
        var mode = new EarlierVersion { Text = "Hi Sam,\n\nThe meeting has moved to Thursday.", Label = "Email reply", Mode = CustomModes.RecordMode };
        versions = RedoVersions.Push(current, versions, mode.Text);
        current = mode;
        Assert.Equal(["Clean-up · Polished", "Clean-up · Standard"], versions.Select(v => v.Label));
        Assert.Equal(original, versions[1]);
        var used = RedoVersions.Use(1, versions, current);
        Assert.NotNull(used);
        Assert.Equal(original, used!.Value.Chosen);
        Assert.Equal(["Email reply", "Clean-up · Polished"], used.Value.Versions.Select(v => v.Label));
    }

    [Fact]
    public async Task APastDictationRedoneAsSlotOnesMode()
    {
        RedoChoice choice = new RedoChoice.Mode(Email.Id);
        var mode = choice.CustomModeIn([Email]);
        Assert.NotNull(mode);
        Assert.True(choice.UsesCleanUpModel);
        var server = new Server { Text = "Hi Sam, the meeting has moved to Thursday." };
        var outcome = await CustomModes.Run(Transcript, server.Route(mode!.Instruction), null);
        Assert.Equal("Hi Sam, the meeting has moved to Thursday.", outcome.Text);
        Assert.Contains("<instruction>", Assert.Single(server.SystemMessages));
        // The mode gone by the time it's chosen: nothing runs, and the record stays as it was.
        Assert.Null(choice.CustomModeIn([]));
    }
}
