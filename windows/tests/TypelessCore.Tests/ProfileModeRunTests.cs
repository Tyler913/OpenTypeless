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
            var data = "data: {\"choices\":[{\"delta\":{\"content\":" + JsonSerializer.Serialize(Text) + "},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";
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
