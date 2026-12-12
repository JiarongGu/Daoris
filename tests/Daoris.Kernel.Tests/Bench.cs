using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>The core on a table: a state opened at a fixed time under a charter, each command stepped through <see cref="Core.Step"/>, and every change kept,
/// so a test reads what the record would hold. No loop, no store, no thread. The charter is the tests' opener: one member, the tester (`role` `tester`), who
/// holds every act firmly and reads `asks`, the address asked where nothing allows, which it binds at each open.</summary>
sealed class Bench
{
    public static readonly Charter Charter = new([Attrs.None.With("role", "tester")],
        [new Condition(0, Effect.Allow, new Match("*", "*", [new Test("consumer.role", Op.Eq, Value.Of("tester"))]))], "asks");

    public readonly State S = new();
    public DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    public readonly Changes All = new();

    public Bench() => Reopen();

    public long Tester { get; private set; }

    public string TesterBox => Boxes.Of(Tester);

    /// <summary>A run begins: the last one's consumers end, the charter's are made afresh, and the new tester (its first member) binds `asks`.</summary>
    public Changes Reopen(Charter? charter = null)
    {
        var open = Core.Open(S, charter ?? Charter, Now);
        All.Add(open);
        Tester = S.Members.First();
        Bind("asks", Tester);
        return open;
    }

    public Sent Send(long from, Message m)
    {
        var o = Core.Step(S, new Command.Send(from, m), Now);
        All.Add(o.Changes);
        return o.Sent!;
    }

    public void Step(Command c) => All.Add(Core.Step(S, c, Now).Changes);

    public void Pass(TimeSpan span)
    {
        Now += span;
        Step(new Command.Tick());
    }

    public static Message Verb(string kind, object body) => new(kind, Kinds.Kernel, "kernel") { Body = JsonSerializer.Serialize(body) };

    public long Start(long? from = null) => Send(from ?? Tester, Verb(Kinds.ConsumerOpen, new { })).Made!.Value;

    /// <summary>Binds an address to a consumer, as a service outside does for a group it serves (a team's inbox, a reviewers' queue).</summary>
    public void Bind(string name, long to) => Assert.Equal(Verdict.Delivered, Send(Tester, Verb(Kinds.AddressBind, new { name, holder = Boxes.Of(to) })).Verdict);

    /// <summary>Sets a consumer's attributes; what they mean is the test's.</summary>
    public void SetAttrs(long consumer, object attrs) => Assert.Equal(Verdict.Delivered, Send(Tester, Verb(Kinds.ConsumerAttrs, new { consumer, attrs })).Verdict);

    public Sent Register(long from, string origin, params Condition[] set) => Send(from, new Message(Kinds.ConditionRegister, Kinds.Kernel, "kernel")
    {
        Body = new JsonObject { ["origin"] = origin, ["conditions"] = new JsonArray([.. set.Select(c => JsonNode.Parse(Rules.ToJson(c)))]) }.ToJsonString(),
    });

    public void Policy(params Condition[] set) => Assert.Equal(Verdict.Delivered, Register(Tester, "policy", set).Verdict);

    public static Condition Rule(Effect effect, string kind, string to = "*", params Test[] when) => new(0, effect, new Match(kind, to, [.. when]));

    public static Message Answer(long ask, string answer, Condition? rule = null) => new(Kinds.Answer, Kinds.Kernel, "answer")
    {
        ReplyTo = ask, Attrs = Attrs.None.With("answer", answer),
        Body = rule is null ? "" : new JsonObject { ["rule"] = JsonNode.Parse(Rules.ToJson(rule)) }.ToJsonString(),
    };

    public IEnumerable<long> Owed(string reader) => S.Pending.TryGetValue(reader, out var lane) ? lane.Keys : [];

    public string Outcome(long seq) => All.Decisions.Last(d => d.Seq == seq).Outcome;

    public IEnumerable<Stored> To(string box, string kind) => All.Messages.Where(m => m.Message.To == box && m.Message.Kind == kind);

    /// <summary>The asks put where nothing allows.</summary>
    public IEnumerable<Stored> Asks => To("asks", Kinds.Ask);
}
