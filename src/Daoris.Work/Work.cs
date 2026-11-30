using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>Asks, quests, the one judge and the row sources. Every state is a fold of a fact log under the home.</summary>
public sealed class Work : IWork
{
    readonly Ledger ledger;
    readonly Policy policy;
    readonly IClock clock;
    readonly WorkRows asks, quests;

    public Work(WorkOptions options)
    {
        clock = options.Clock ?? new SystemClock();
        ledger = new Ledger(options.Home, clock);
        policy = new Policy(options.Home, clock);
        asks = new WorkRows("ask", () => WorkRows.AskRows(ledger.Asks(), ledger.Quests(), clock.Now));
        quests = new WorkRows("quest", () => WorkRows.QuestRows(ledger.Quests(), clock.Now));
    }

    public IReadOnlyList<IRowSource> Rows => [asks, quests];

    public Task<AskId> AskAsync(string words, IReadOnlyList<Requirement> requirements, CancellationToken ct) =>
        Changed(() => ledger.Ask(words, requirements));

    public Task<QuestId> PublishAsync(AskId ask, RepoId repo, string title, string brief, CancellationToken ct) =>
        Changed(() => ledger.PublishAsync(ask, repo.Value, title, brief, ct));

    public Task<bool> TakeAsync(QuestId quest, string taker, CancellationToken ct) => Changed(() => ledger.TakeAsync(quest, taker, ct));

    public Task CloseAsync(QuestId quest, Closing closing, CancellationToken ct) => Changed(() => ledger.CloseAsync(quest, closing, ct));

    public Verdict Judge(Act act) => policy.Judge(act);

    public Task<Proposal> ProposeAsync(IReadOnlyList<RiskRow> rows, CancellationToken ct) => Task.FromResult(policy.Propose(rows));

    public Task AcceptAsync(string proposalId, string digest, Channel channel, CancellationToken ct) =>
        policy.AcceptAsync(proposalId, digest, channel, ct);

    async Task<T> Changed<T>(Func<Task<T>> write)
    {
        var result = await write();
        asks.Refresh();
        quests.Refresh();
        return result;
    }

    Task<T> Changed<T>(Func<T> write) => Changed(() => Task.FromResult(write()));

    async Task Changed(Func<Task> write) => await Changed<object?>(async () => { await write(); return null; });
}
