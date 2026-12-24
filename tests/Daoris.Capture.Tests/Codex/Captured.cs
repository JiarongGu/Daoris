using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Daoris.Captures.Codex;
using Daoris.Configuration;
using Daoris.Driver.Codex;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Captures.Tests;

sealed class Captured(Recording tape)
{
    public Recording Tape => tape;
    public readonly List<Report> Reports = [];
    public readonly List<(int First, List<Report> Reports)> Turns = [];
    public readonly Dictionary<ActId, JsonNode> Requests = [];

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
        var start = new RunStart("capture", number, new("codex", "gpt-6.3-astra"), OwnRules.Free,
            ImmutableSortedDictionary<string, RunDoor>.Empty.Add(Session.HandBack, new("return", "Finish", "result")),
            [], null, mark, "$work", ImmutableSortedDictionary<string, string>.Empty.Add("CODEX_HOME", "$home"));
        var launch = Launch.For(start, new(start.Env, StringComparison.Ordinal));
        // Recorded before the launch closed these two and asked for the skills (note 117).
        Assert.Equal<string>([.. tape.Arguments, "-c", "notify=[]", "-c", "developer_instructions=\"\""], [.. launch.Arguments]);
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
                    state = Apply(method == "turn/start" ? Codec.Turn(state, ++turn, new(turn, Entry.Message, text, From: RuntimeProtocol.Person), client)
                        : Codec.Say(state, turn, new(turn + 1, Entry.Message, text, From: RuntimeProtocol.Person), client));
                }
                if (frame["result"]?["success"] != null)
                    state = Apply(Codec.Result(state, Reports.OfType<ActProposed>().Last().Act, ActEnd.Done,
                        frame["result"]!["contentItems"]![0]!["text"]!.ToString()));
                if (frame["result"]?["decision"] is { } decision)
                {
                    var act = Assert.Single(Requests, pair => JsonNode.DeepEquals(pair.Value, frame["id"]) && pair.Key.Turn == turn).Key;
                    state = Apply(Codec.Decide(state, act, decision.ToString() == "accept"));
                }
                var sent = method == "turn/interrupt" ? stale! : outgoing.Dequeue();
                Assert.Equal(method, sent["method"]?.ToString());
                if (method != null && frame["id"] != null) ids.Add(frame["id"]!.ToString(), sent["id"]!.ToString());
                if (method?.StartsWith("turn/") == true) Assert.True(JsonNode.DeepEquals(p, sent["params"]), line.Source);
                if (method == null)
                {
                    Assert.True(JsonNode.DeepEquals(frame["id"], sent["id"]), line.Source);
                    Assert.True(JsonNode.DeepEquals(frame, sent), line.Source);
                }
                continue;
            }
            if (!CodexScrub.Restore(frame, ids)) continue;
            // Reserve the preceding turn's interrupt while its state is live. The tape sends it in the next turn.
            if (method == "turn/completed" && p!["turn"]!["id"]!.ToString() == stop)
            {
                var interrupt = Codec.Interrupt(state, turn);
                stale = JsonNode.Parse(Assert.Single(interrupt.Lines));
                state = interrupt.State;
            }
            // One made-up kind of message before every recorded line is recorded and breaks nothing.
            const string future = """{"method":"future/kind","params":{"threadId":"elsewhere","detail":{}}}""";
            var made = Codec.Read(state, future);
            Assert.Equal(new Malformed(future), Assert.Single(made.Reports));
            Assert.Equal(state, made.State);
            var read = Codec.Read(state, frame.ToJsonString());
            Assert.True(!read.Reports.Any(r => r is Malformed or RunEnded), line.Source);
            if (method == null && stale != null && JsonNode.DeepEquals(frame["id"], stale["id"]))
            {
                Assert.Equal(-32600, frame["error"]!["code"]!.GetValue<int>());
                Assert.Contains(Turns[^1].Reports, r => r is Ran { Turn: 8 });
                Assert.DoesNotContain(Turns[^1].Reports, r => r is TurnEnded);
                Assert.Empty(read.Reports);
                Assert.Empty(read.Lines);
                // The old id was outstanding exactly once. A duplicate rejection is now unsolicited.
                Assert.IsType<Malformed>(Assert.Single(Codec.Read(read.State, frame.ToJsonString()).Reports));
                stale = null;
            }
            state = Apply(read);
            if (!read.RuleFolders.IsEmpty) state = Apply(Codec.Rules(state, read.RuleFolders.ToDictionary(f => f, _ => Array.Empty<string>())));
            if (method?.EndsWith("/requestApproval") == true)
            {
                var act = Assert.IsType<ActProposed>(Assert.Single(read.Reports));
                Assert.True(act.NeedsDecision);
                Assert.Empty(read.Lines);
                Requests.Add(act.Act, frame["id"]!);
            }
        }
        Assert.Equal(Side.Exit, tape.Lines[^1].Side);
        Assert.Null(stale);
        Assert.Empty(outgoing);

        Protocol Apply(Reading read)
        {
            Reports.AddRange(read.Reports);
            if (Turns.Count > 0) Turns[^1].Reports.AddRange(read.Reports);
            var state = read.State;
            foreach (var line in read.Lines.Select(l => JsonNode.Parse(l)!))
                if (line["method"]?.ToString() != "skills/list") outgoing.Enqueue(line);
                else state = Apply(Codec.Read(state, new JsonObject { ["id"] = line["id"]!.DeepClone(), ["result"] = new JsonObject { ["data"] = new JsonArray() } }.ToJsonString()));
            return state;
        }
    }
}
