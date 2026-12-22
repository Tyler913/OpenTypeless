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
}
