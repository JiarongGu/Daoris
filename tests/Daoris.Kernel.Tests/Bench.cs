using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>The core on a table: a state opened at a fixed time under a charter and the tests' lease, each command stepped through <see cref="Core.Step"/>,
/// and every change kept, so a test reads what the record would hold. No loop, no store, no thread. The charter is the tests' opener: one member, the tester
/// (`role` `tester`), who holds every act firmly and reads `asks`, the address asked where nothing allows, which it binds at each open.</summary>
sealed class Bench
{
    public static readonly Charter Charter = new([Attrs.None.With("role", "tester")],
        [new Condition(0, Effect.Allow, new Match("*", "*", [new Test("consumer.role", Op.Eq, Value.Of("tester"))]))], "asks");

    public readonly State S = new();
    public DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    public readonly Changes All = new();

    public Bench() => Reopen();

    public long Tester { get; private set; }

    /// <summary>A run begins: the last one's consumers end, the charter's are made afresh, and the new tester (its first member) binds `asks`.</summary>
    public Changes Reopen(Charter? charter = null)
    {
        var open = Core.Open(S, charter ?? Charter, FakeClock.Lease, Now);
        All.Add(open);
        Tester = S.Members.First();
        Bind("asks", Tester);
        return open;
    }

    public Sent Send(long from, Message m) => Step(new Command.Send(from, m)).Sent!;

    /// <summary>A command stepped now, what it writes kept.</summary>
    public Outcome Step(Command c)
    {
        var o = Core.Step(S, c, Now);
        All.Add(o.Changes);
        return o;
    }

    public void Pass(TimeSpan span)
    {
        Now += span;
        Step(new Command.Tick());
    }

    public static Message Verb(string kind, object body) => new(kind, Kinds.Kernel, "kernel") { Body = JsonSerializer.Serialize(body) };

    /// <summary>A message about one consumer, which it alone reads.</summary>
    public static Message About(long consumer, string kind, string subject = "task-1") => new(kind, null, subject) { About = consumer };

    /// <summary>A message about no one: each group that reads its kind reads it.</summary>
    public static Message Broadcast(string kind, string subject = "task-1") => new(kind, null, subject);

    /// <summary>The tester makes a group: one that takes, under its limit and its lease (the tests' where none is given), or one that watches.</summary>
    public void Group(string name, string[] kinds, int limit = 1, TimeSpan? lease = null, bool watches = false) => Assert.Equal(Verdict.Delivered,
        Send(Tester, Verb("kernel.group.create", new { name, kinds, limit, lease = (long)(lease ?? FakeClock.Lease).TotalMilliseconds, watches })).Verdict);

    /// <summary>A consumer joined to a group, by the tester or by the one given.</summary>
    public Sent Join(string group, long consumer, long? by = null) => Send(by ?? Tester, Verb("kernel.group.join", new { group, consumer }));

    /// <summary>An answer: it names no one, and the kernel makes it about the request's maker, `re` the request.</summary>
    public static Message Done(string kind = "done@1", string subject = "task-1") => new(kind, null, subject);

    /// <summary>An ask's answer, `refuse`, `once` or `always`, and the rule an always may carry.</summary>
    public static Message Said(string answer, Condition? rule = null) => new("answer@1", null, "answer")
    {
        Attrs = Attrs.None.With("answer", answer), Body = rule is null ? "" : new JsonObject { ["rule"] = JsonNode.Parse(Rules.ToJson(rule)) }.ToJsonString(),
    };

    /// <summary>The take a read made, none where the consumer may read nothing.</summary>
    public Take? Read(long consumer)
    {
        var o = Step(new Command.Read(consumer));
        if (o.Took is { } t) receipts[(consumer, t.Seq)] = t.Receipt;
        return o.Took;
    }

    /// <summary>The receipt of the consumer's take of a message: the one it holds, or else a new one, each take its reads make on the way held.</summary>
    public long Take(long consumer, long seq)
    {
        if (receipts.TryGetValue((consumer, seq), out var held) && S.Takes.ContainsKey(held)) return held;
        while (Read(consumer) is { } take)
            if (take.Seq == seq) return take.Receipt;
        throw new InvalidOperationException($"consumer {consumer} reads no {seq}");
    }

    readonly Dictionary<(long, long), long> receipts = [];

    public Sent Ack(long consumer, long receipt, Message? answer = null) => Step(new Command.Ack(consumer, receipt, answer)).Sent!;

    /// <summary>The consumer takes the request and answers it.</summary>
    public Sent Reply(long by, long request, Message? answer = null) => Ack(by, Take(by, request), answer ?? Done());

    /// <summary>The consumer takes the ask and answers it.</summary>
    public Sent Answer(long by, long ask, string answer, Condition? rule = null) => Ack(by, Take(by, ask), Said(answer, rule));

    public long Start(long? from = null) => Send(from ?? Tester, Verb(Kinds.ConsumerOpen, new { })).Made!.Value;

    /// <summary>Binds an address to a consumer, as a service outside does for a group it serves (a team's work, a reviewers' queue).</summary>
    public void Bind(string name, long to) => Assert.Equal(Verdict.Delivered, Send(Tester, Verb(Kinds.AddressBind, new { name, holder = to })).Verdict);

    /// <summary>Sets a consumer's attributes; what they mean is the test's.</summary>
    public void SetAttrs(long consumer, object attrs) => Assert.Equal(Verdict.Delivered, Send(Tester, Verb(Kinds.ConsumerAttrs, new { consumer, attrs })).Verdict);

    public Sent Register(long from, string origin, params Condition[] set) => Send(from, new Message(Kinds.ConditionRegister, Kinds.Kernel, "kernel")
    {
        Body = new JsonObject { ["origin"] = origin, ["conditions"] = new JsonArray([.. set.Select(c => JsonNode.Parse(Rules.ToJson(c)))]) }.ToJsonString(),
    });

    public void Policy(params Condition[] set) => Assert.Equal(Verdict.Delivered, Register(Tester, "policy", set).Verdict);

    public static Condition Rule(Effect effect, string kind, string to = "*", params Test[] when) => new(0, effect, new Match(kind, to, [.. when]));

    /// <summary>What is owed at an address, in the record.</summary>
    public IEnumerable<long> Owed(string address) => S.Pending.TryGetValue(address, out var lane) ? lane.Keys : [];

    /// <summary>What is about a consumer and not yet settled, in memory only.</summary>
    public IEnumerable<long> Unread(long consumer) => S.Unread.TryGetValue(consumer, out var mine) ? mine.Keys : [];

    public string Outcome(long seq) => All.Decisions.Last(d => d.Seq == seq).Outcome;

    public IEnumerable<Stored> At(string address, string kind) => All.Messages.Where(m => m.Message.To == address && m.Message.Kind == kind);

    public IEnumerable<Stored> Told(long consumer, string kind) => All.Messages.Where(m => m.Message.About == consumer && m.Message.Kind == kind);

    /// <summary>The asks put where nothing allows.</summary>
    public IEnumerable<Stored> Asks => At("asks", Kinds.Ask);
}
