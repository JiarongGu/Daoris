using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>The core on a table: a state opened at a fixed time under a charter and the tests' lease, each command stepped through <see cref="Core.Step"/>,
/// and every change kept, so a test reads what the record would hold. No loop and no thread; each open reads its state back from a record of every change
/// kept, as a restart does. The charter is the tests' opener: one member, the tester (`role` `tester`), who holds every act firmly and, unless the bench is
/// made without it, makes the group `asks`, which reads `gate.ask`, and joins it at each open.</summary>
sealed class Bench
{
    public static readonly Charter Charter = new([Attrs.None.With("role", "tester")],
        [new Condition(0, Effect.Allow, new Match("*", [new Test("consumer.role", Op.Eq, Value.Of("tester"))]))]);

    readonly bool asks;
    public State S { get; private set; } = new();
    public DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    public readonly Changes All = new();

    public Bench(bool asks = true)
    {
        this.asks = asks;
        Reopen();
    }

    public long Tester { get; private set; }

    public void WithRecord(Action<IStore> read)
    {
        using var store = new SqliteStore(":memory:");
        store.Commit(All);
        read(store);
    }

    /// <summary>A run begins on what the record holds, what memory alone kept gone: the last one's consumers end, the charter's are made afresh, and the new
    /// tester (its first member) joins `asks`.</summary>
    public Changes Reopen(Charter? charter = null)
    {
        var (keys, endings) = (S.Keys, S.Endings);
        WithRecord(store => S = State.From(store.Load()));
        (S.Keys, S.Endings) = (keys, endings);
        var open = Core.Open(S, charter ?? Charter, FakeClock.Lease, Now);
        All.Add(open);
        Tester = S.Members.First();
        if (asks)
        {
            Group("asks", [Kinds.Ask], limit: 100);
            Assert.Equal(Verdict.Admitted, Join("asks", Tester).Verdict);
        }
        return open;
    }

    public Sent Send(long from, Message m) => Step(new Command.Send(from, m)).Sent!;

    /// <summary>Steps one batch, keeps what it writes and returns the last command's outcome.</summary>
    public Outcome Step(params Command[] batch)
    {
        var steps = batch.Select(c => Core.Step(S, c, Now)).ToList();
        foreach (var step in steps) All.Add(step.Changes);
        if (S.Replaying.Count > 0) WithRecord(store => { while (S.Replaying.Count > 0) Microkernel.Replay(S, store); });
        return steps[^1];
    }

    public void Pass(TimeSpan span)
    {
        Now += span;
        Step(new Command.Tick());
    }

    public static Message Verb(string kind, object body) => new(kind, "kernel") { Body = JsonSerializer.Serialize(body) };

    /// <summary>A message about one consumer, which it alone reads.</summary>
    public static Message About(long consumer, string kind, string subject = "task-1") => new(kind, subject) { About = consumer };

    /// <summary>A note about one consumer: what it reads, needing no answer.</summary>
    public static Message Note(long about, string subject = "task-1") => About(about, "note@1", subject);

    /// <summary>A message about no one: each group that reads its kind reads it.</summary>
    public static Message Broadcast(string kind, string subject = "task-1") => new(kind, subject);

    /// <summary>The tester makes a group: one that takes, under its limit and its lease (the tests' where none is given), or one that watches.</summary>
    public void Group(string name, string[] kinds, int limit = 1, TimeSpan? lease = null, bool watches = false,
        bool startAtCommit = false, Verdict expected = Verdict.Admitted) =>
        Assert.Equal(expected, Send(Tester, Verb(Kinds.GroupCreate,
            new { name, kinds, limit, lease = (long)(lease ?? FakeClock.Lease).TotalMilliseconds, watches, startAtCommit })).Verdict);

    /// <summary>A consumer joined to a group, by the tester or by the one given.</summary>
    public Sent Join(string group, long consumer, long? by = null) => Send(by ?? Tester, Verb(Kinds.GroupJoin, new { group, consumer }));

    /// <summary>An answer: it names no one, and the kernel makes it about the request's maker, `re` the request.</summary>
    public static Message Done(string kind = "done@1", string subject = "task-1") => new(kind, subject);

    /// <summary>An ask's answer, `refuse`, `once` or `always`, and the rule an always may carry.</summary>
    public static Message Said(string answer, Condition? rule = null) => new("answer@1", "answer")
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

    /// <summary>Sets a consumer's attributes; what they mean is the test's.</summary>
    public void SetAttrs(long consumer, object attrs) => Assert.Equal(Verdict.Admitted, Send(Tester, Verb(Kinds.ConsumerAttrs, new { consumer, attrs })).Verdict);

    public Sent Register(long from, string origin, params Condition[] set) => Send(from, Registration(origin, set));

    /// <summary>A set of rules, registered under its origin by whoever sends it.</summary>
    public static Message Registration(string origin, params Condition[] set) => new(Kinds.ConditionRegister, "kernel")
    {
        Body = new JsonObject { ["origin"] = origin, ["conditions"] = new JsonArray([.. set.Select(c => JsonNode.Parse(Rules.ToJson(c)))]) }.ToJsonString(),
    };

    public void Policy(params Condition[] set) => Assert.Equal(Verdict.Admitted, Register(Tester, "policy", set).Verdict);

    public static Condition Rule(Effect effect, string kind, params Test[] when) => new(0, effect, new Match(kind, [.. when]));

    /// <summary>What waits in a group's reading.</summary>
    public IEnumerable<long> Waiting(string group) => S.Rows(new Reading(group)).Values.Select(r => r.Seq);

    /// <summary>What is about a consumer and not yet settled, in memory only.</summary>
    public IEnumerable<long> Unread(long consumer) => S.Rows(new Reading(null, consumer)).Values.Select(r => r.Seq);

    public string Outcome(long seq) => All.Decisions.Last(d => d.Seq == seq).Outcome;

    public IEnumerable<Stored> Told(long consumer, string kind) => All.Messages.Where(m => m.Message.About == consumer && m.Message.Kind == kind);

    /// <summary>The asks the kernel put, one for each holding.</summary>
    public IEnumerable<Stored> Asks => All.Messages.Where(m => m.Message.Kind == Kinds.Ask);

    /// <summary>What an ask's body asks: each rule at the level it stood at (`rule@level`), then each level no rule allowed (`@level`).</summary>
    public static string[] Asked(Stored ask)
    {
        var body = JsonNode.Parse(ask.Message.Body)!;
        return [.. body["asked"]!.AsArray().Select(p => $"{p!["rule"]}@{p["level"]}"), .. body["lacking"]!.AsArray().Select(l => $"@{l}")];
    }
}
