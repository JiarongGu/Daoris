using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Daoris.Captures;
using Daoris.Configuration;
using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex.Tests;

// Preserve the original lines for findings. Only the codec needs the client's RPC ids restored.
sealed class Captured(Recording tape)
{
    public Recording Tape => tape;
    public readonly List<Report> Reports = [];
    public readonly List<(int First, List<Report> Reports)> Turns = [];
    public readonly Dictionary<ActId, JsonNode> Accepted = [];

    public static IEnumerable<Captured> Play()
    {
        var set = CaptureSet.Load(Path.Combine(AppContext.BaseDirectory, "CodexCaptures", "674fcfff-3667-464c-b591-31f468d174a5.json"));
        string? mark = null;
        var turn = 0;
        foreach (var (index, recording) in set.Runs.Index())
        {
            var run = new Captured(recording);
            run.Read(index + 1, mark, turn);
            mark = Assert.Single(run.Reports.OfType<Ready>()).Mark;
            Assert.NotNull(mark);
            turn += run.Turns.Count;
            yield return run;
        }
    }

    void Read(int number, string? mark, int turn)
    {
        var start = new RunStart("capture", number, new("codex", "gpt-6.3-astra"), Harness.Full,
            ImmutableSortedDictionary<string, RunDoor>.Empty.Add(Session.HandBack, new("return", "Finish", "result")),
            [], null, mark, "$work", ImmutableSortedDictionary<string, string>.Empty.Add("CODEX_HOME", "$home"));
        var launch = Launch.For(start, start.Env);
        Assert.Equal(tape.Arguments, launch.Arguments);
        var outgoing = new Queue<JsonNode>();
        var ids = new Dictionary<string, string>();
        var stop = tape.Lines.Where(l => l.Side == Side.In).Select(l => JsonNode.Parse(l.Wire)!)
            .SingleOrDefault(f => f["method"]?.ToString() == "turn/interrupt")?["params"]?["turnId"]?.ToString();
        JsonNode? stale = null;
        var state = Apply(Codec.Open(launch, "tree"));
        foreach (var (index, line) in tape.Lines.Index())
        {
            if (line.Side == Side.Error) continue;
            if (line.Side == Side.Exit)
            {
                Assert.Equal("0", line.Wire);
                Assert.True(Codec.Read(state, null).EndOfStream);
                continue;
            }
            var frame = JsonNode.Parse(line.Wire)!;
            var method = frame["method"]?.ToString();
            var p = frame["params"];
            if (line.Side == Side.In)
            {
                if (method is "turn/start" or "turn/steer")
                {
                    var text = p!["input"]![0]!["text"]!.ToString();
                    var client = p["clientUserMessageId"]!.ToString();
                    if (method == "turn/start") Turns.Add((index, []));
                    state = Apply(method == "turn/start" ? Codec.Turn(state, ++turn, new(turn, Entry.Message, text), client)
                        : Codec.Say(state, turn, new(turn + 1, Entry.Message, text), client));
                }
                if (frame["result"]?["success"] != null)
                    state = Apply(Codec.Result(state, Reports.OfType<ActProposed>().Last().Act, ActEnd.Done,
                        frame["result"]!["contentItems"]![0]!["text"]!.ToString()));
                var sent = method == "turn/interrupt" ? stale! : outgoing.Dequeue();
                Assert.Equal(method, sent["method"]?.ToString());
                if (method != null && frame["id"] != null) ids.Add(frame["id"]!.ToString(), sent["id"]!.ToString());
                if (method?.StartsWith("turn/") == true) Assert.True(JsonNode.DeepEquals(p, sent["params"]), line.Source);
                if (method == null)
                {
                    Assert.True(JsonNode.DeepEquals(frame["id"], sent["id"]), line.Source);
                    if (frame["result"]?["decision"] == null) Assert.True(JsonNode.DeepEquals(frame, sent), line.Source);
                }
                continue;
            }
            // The scrubber erased notification names, layer sources and all quota buckets.
            if (method == "[redacted]" && frame["id"] == null) continue;
            if (method == null) frame["id"] = ids[frame["id"]!.ToString()];
            if (frame["id"]?.ToString() == "config/read")
                foreach (var layer in frame["result"]!["layers"]!.AsArray())
                    if (layer!["name"]!["type"]!.ToString() == "[redacted]") layer["name"]!["type"] = "sessionFlags";
            if (frame["id"]?.ToString() == "account/rateLimits/read") frame["result"]!["rateLimits"] ??= new JsonObject();
            if (method == "account/rateLimits/updated") p!["rateLimits"] ??= new JsonObject();
            // Reserve the preceding turn's interrupt while its state is live. The tape sends it in the next turn.
            if (method == "turn/completed" && p!["turn"]!["id"]!.ToString() == stop)
            {
                var interrupt = Codec.Interrupt(state, turn);
                stale = JsonNode.Parse(Assert.Single(interrupt.Lines));
                state = interrupt.State;
            }
            var read = Codec.Read(state, frame.ToJsonString());
            Assert.True(!read.Reports.Any(r => r is Malformed or RunEnded), line.Source);
            state = Apply(read);
            if (!read.RuleFolders.IsEmpty) state = Apply(Codec.Rules(state, read.RuleFolders.ToDictionary(f => f, _ => Array.Empty<string>())));
            if (method?.EndsWith("/requestApproval") == true)
            {
                var act = Assert.IsType<ActProposed>(Assert.Single(read.Reports));
                var answer = JsonNode.Parse(Assert.Single(read.Lines))!;
                Assert.Equal("accept", answer["result"]!["decision"]!.ToString());
                Accepted.Add(act.Act, answer["id"]!);
            }
        }
        Assert.Equal(Side.Exit, tape.Lines[^1].Side);
        Assert.Empty(outgoing);

        Protocol Apply(Reading read)
        {
            Reports.AddRange(read.Reports);
            if (Turns.Count > 0) Turns[^1].Reports.AddRange(read.Reports);
            foreach (var line in read.Lines) outgoing.Enqueue(JsonNode.Parse(line)!);
            return read.State;
        }
    }
}
