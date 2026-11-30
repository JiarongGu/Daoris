using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Daoris.Agents;
using Daoris.Agents.Tests;
using Channel = System.Threading.Channels.Channel;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Delivery.Tests;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;
using RunFact = Daoris.Delivery.RunFact;
using Slots = Daoris.Copies.Copies;
using DeliveryUnit = Daoris.Delivery.Delivery;
using WorkUnit = Daoris.Work.Work;

namespace Daoris.Lines.Tests;

/// <summary>A delivery that also lets a test say what a check answered, as the proof being built beside this unit will: every other call is
/// the real one's.</summary>
sealed class WatchedDelivery(IDelivery inner) : IDelivery
{
    readonly List<Channel<RunFact>> subscribers = [];

    public void Inject(RunFact fact)
    {
        lock (subscribers) foreach (var s in subscribers) s.Writer.TryWrite(fact);
    }

    public async IAsyncEnumerable<RunFact> Watch(RunId run, [EnumeratorCancellation] CancellationToken ct)
    {
        var merged = Channel.CreateUnbounded<RunFact>();
        lock (subscribers) subscribers.Add(merged);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _ = Task.Run(async () =>
        {
            try { await foreach (var fact in inner.Watch(run, stop.Token)) merged.Writer.TryWrite(fact); }
            catch (OperationCanceledException) { }
        }, CancellationToken.None);
        try { await foreach (var fact in merged.Reader.ReadAllAsync(ct)) yield return fact; }
        finally
        {
            stop.Cancel();
            lock (subscribers) subscribers.Remove(merged);
        }
    }

    public Task<RunId> StartAsync(RepoId repo, string quest, string branch, CancellationToken ct) => inner.StartAsync(repo, quest, branch, ct);
    public bool FailNextSubmit;
    public Task SubmitAsync(RunId run, string commit, CancellationToken ct) =>
        FailNextSubmit ? Task.Run(() => { FailNextSubmit = false; throw new IOException("the submit failed once"); }) : inner.SubmitAsync(run, commit, ct);
    public Task StopAsync(RunId run, string reason, CancellationToken ct) => inner.StopAsync(run, reason, ct);
    public Waiting Judge(RunId run) => inner.Judge(run);
    public Task LookAsync(CancellationToken ct) => inner.LookAsync(ct);
    public IRowSource Rows => inner.Rows;
}

/// <summary>The real work, except that a close can be made to fail once.</summary>
sealed class FlakyWork(IWork inner) : IWork
{
    public bool FailNextClose;

    public Task CloseAsync(QuestId quest, Closing closing, CancellationToken ct) =>
        FailNextClose ? Task.Run(() => { FailNextClose = false; throw new IOException("the close failed once"); }) : inner.CloseAsync(quest, closing, ct);

    public Task<AskId> AskAsync(string words, IReadOnlyList<Requirement> requirements, CancellationToken ct) => inner.AskAsync(words, requirements, ct);
    public Task<QuestId> PublishAsync(AskId ask, RepoId repo, string title, string brief, CancellationToken ct) => inner.PublishAsync(ask, repo, title, brief, ct);
    public Task<bool> TakeAsync(QuestId quest, string taker, CancellationToken ct) => inner.TakeAsync(quest, taker, ct);
    public Task<QuestionId> AskAsync(Question question, CancellationToken ct) => inner.AskAsync(question, ct);
    public Task AnswerAsync(QuestionId id, Daoris.Kernel.Outcome outcome, string words, Daoris.Work.Channel channel, CancellationToken ct) => inner.AnswerAsync(id, outcome, words, channel, ct);
    public IAsyncEnumerable<QuestionAnswer> Answers(string asker, CancellationToken ct) => inner.Answers(asker, ct);
    public Verdict Judge(Daoris.Work.Act act) => inner.Judge(act);
    public Task<Proposal> ProposeAsync(IReadOnlyList<RiskRow> rows, CancellationToken ct) => inner.ProposeAsync(rows, ct);
    public Task AcceptAsync(string proposalId, string digest, Daoris.Work.Channel channel, CancellationToken ct) => inner.AcceptAsync(proposalId, digest, channel, ct);
    public IReadOnlyList<IRowSource> Rows => inner.Rows;
}

sealed class RecordingSupervision : ISupervision
{
    public readonly List<(string Role, LineId Line)> Asked = [];

    public Task<bool> AskAsync(string role, LineId line, string question, CancellationToken ct)
    {
        lock (Asked) Asked.Add((role, line));
        return Task.FromResult(false);
    }
}

/// <summary>A scratch repository `r` on `main`, the real copies, delivery and work over it, the stub agent behind an account, and lines.</summary>
sealed class World : IDisposable
{
    public static readonly RepoId Id = new("r");
    public static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(90)).Token;
    public const string Trailer = "Co-Authored-By: Test Maker <maker@example.invalid>";

    public readonly Scratch Scratch = new();
    public readonly FakeClock Clock = new();
    public readonly Repo Repo;
    public readonly Slots Copies;
    public readonly WatchedDelivery Delivery;
    public readonly FlakyWork Work;
    public readonly AgentFleet Fleet;
    public readonly RecordingSupervision Supervision = new();
    public readonly Lines Lines;
    public readonly string StubHome;

    public World(int max = 2)
    {
        Repo = new Repo(Scratch);
        Repo.Commit("a.txt", "one\n", "base");
        Copies = new Slots(new CopiesOptions(_ => Repo.Folder, Scratch.Sub("root"), Scratch.Sub("copies-state")) { Max = max });
        Delivery = new WatchedDelivery(new DeliveryUnit(new DeliveryOptions(Copies, _ => Repo.Folder, Scratch.Sub("runs"),
            new Leases(new FileStore(Scratch.Sub("leases")), Clock), Clock)));
        Work = new FlakyWork(new WorkUnit(new WorkOptions(Scratch.Sub("work"), Clock)));

        var accounts = new Accounts(new FileStore(Scratch.Sub("accounts")), Clock, TestAgents.All);
        var stub = Path.Combine(AppContext.BaseDirectory, "Daoris.Agents.Stub" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        Fleet = new AgentFleet(accounts, new HeldProcesses(Scratch.Sub("held"), Clock), Clock, new AgentFleetOptions
        {
            Programs = new Dictionary<string, string> { ["stub"] = stub },
            Zone = TimeZoneInfo.Utc,
            OpenTimeout = TimeSpan.FromSeconds(60),
        });
        StubHome = Scratch.Sub("stub-home");
        var account = accounts.Add(TestAgents.Stub, "a", StubHome);
        if (Fleet.SignInAsync(account, Bound).Result != true) throw new InvalidOperationException("the stub would not sign in");
        Lines = new Lines(new LinesOptions(Work, Delivery, Copies, Fleet, Scratch.Sub("lines-state"), TestAgents.Stub)
        {
            Clock = Clock, Supervision = Supervision, Trailer = Trailer,
            AccountName = id => accounts.List().Single(a => a.Id == id).Name,
        });
    }

    /// <summary>An ask, published as a quest.</summary>
    public async Task<QuestId> Quest(string title, string brief, string ask = "Add a file.")
    {
        var asked = await Work.AskAsync(ask, [new Requirement("a file is added", null)], Bound);
        return await Work.PublishAsync(asked, Id, title, brief, Bound);
    }

    public async Task<LineId> Start(string title, string brief) => await Lines.StartAsync(await Quest(title, brief), Id, Bound);

    public IReadOnlyList<LineFact> Facts(LineId line) => Lines.Facts(line);

    public RunId RunOf(LineId line) => new(Facts(line).OfType<Started>().Single().Run);

    public string Turns(LineId line) =>
        File.ReadAllText(Path.Combine(StubHome, "conversations", Facts(line).OfType<PartOpened>().First().Conversation));

    /// <summary>Waits for what the line's facts will show; a wait that never ends fails the test instead of hanging it.</summary>
    public async Task Until(LineId line, Func<IReadOnlyList<LineFact>, bool> done, string what)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (!done(Facts(line)))
        {
            if (stop.IsCancellationRequested) throw new TimeoutException("never saw: " + what);
            await Task.Delay(25);
        }
    }

    /// <summary>The first row of a kind that satisfies the test, from the snapshot or a later change.</summary>
    public static async Task<Row> RowWhere(IRowSource source, Func<Row, bool> match)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await foreach (var change in source.Watch(stop.Token))
            if (change is Upserted u && match(u.Row)) return u.Row;
        throw new InvalidOperationException("no row matched");
    }

    public IRowSource WorkRows(string kind) => Work.Rows.Single(r => r.Kind == kind);

    public void Dispose()
    {
        Lines.Dispose();
        Fleet.Dispose();
        Copies.Dispose();
        Scratch.Dispose();
    }
}
