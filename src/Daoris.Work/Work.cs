using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>Asks, quests, the one judge and the row sources. Every state is a fold of a fact log under the home.</summary>
public sealed class Work : IWork
{
    readonly Ledger ledger;
    readonly Policy policy;
    readonly IClock clock;
    readonly IActors actors;
    readonly Questions questions;
    readonly WorkRows asks, quests, questionRows;

    public Work(WorkOptions options)
    {
        clock = options.Clock ?? new SystemClock();
        ledger = new Ledger(options.Home, clock);
        policy = new Policy(options.Home, clock);
        asks = new WorkRows("ask", () => WorkRows.AskRows(ledger.Asks(), ledger.Quests(), clock.Now));
        quests = new WorkRows("quest", () => WorkRows.QuestRows(ledger.Quests(), clock.Now));
        actors = options.Actors ?? new Actors(Path.Combine(options.Home, "actors"), clock);
        questions = new Questions(options.Home, clock, actors);
        questionRows = new WorkRows("question", () => WorkRows.QuestionRows(questions.States(), clock.Now), PressQuestion);
    }

    public IActors Actors => actors;

    public IReadOnlyList<IRowSource> Rows => [asks, quests, questionRows];

    public Task<AskId> AskAsync(string words, IReadOnlyList<Requirement> requirements, CancellationToken ct) =>
        Changed(() => ledger.Ask(words, requirements));

    public Task<QuestId> PublishAsync(AskId ask, RepoId repo, string title, string brief, CancellationToken ct) =>
        Changed(() => ledger.PublishAsync(ask, repo.Value, title, brief, ct));

    public Task<bool> TakeAsync(QuestId quest, string taker, CancellationToken ct) => Changed(() => ledger.TakeAsync(quest, taker, ct));

    public Task CloseAsync(QuestId quest, Closing closing, CancellationToken ct) => Changed(() => ledger.CloseAsync(quest, closing, ct));

    /// <summary>A question reaches the owner only for an act the judge classes owner; the flag alone is never enough.</summary>
    public Task<QuestionId> AskAsync(Question question, CancellationToken ct)
    {
        question.Check();
        if (question.ToOwner && (string.IsNullOrWhiteSpace(question.ActKind)
            || Judge(new Act(question.ActKind, Casting.Normalize(question.Place), question.Asker, [])) is not { Class: Class.Owner, Rule: not "unknown-kind" }))
            throw WorkWords.Refuse("the policy does not make this the owner's", WorkWords.RefusedNotOwners);
        return Changed(() => questions.AskAsync(question, ct));
    }

    /// <summary>Written when a holder is started for a role's question: only that session may answer it.</summary>
    public Task BindHolderAsync(QuestionId id, string session, Holder holder, CancellationToken ct) => Changed(() => questions.BindHolderAsync(id, session, holder, ct));

    /// <summary>The holder could not answer: the question moves up its line, or is the final exit.</summary>
    internal Task MoveUpAsync(QuestionId id, Holder failed, string why, CancellationToken ct) => Changed(() => questions.MoveUpAsync(id, failed, why, ct));

    internal string? BoundSession(QuestionId id) => questions.BoundSession(id);

    /// <summary>The questions a holder is yet to answer, and what to wait on for the next change.</summary>
    internal IReadOnlyList<QuestionState> Unanswered() => [.. questions.States().Where(q => q.Answer is null && q.Held == "role" && q.Holder is not null)];

    internal Task QuestionsChanged => questions.Changes;

    /// <summary>Looks again for a holder of each vacant role, and says a vacancy that reached its deadline; the holder runner calls it on each turn of its loop.</summary>
    internal async Task RevisitAsync(CancellationToken ct)
    {
        if (await questions.RevisitAsync(ct)) questionRows.Refresh();
    }

    public Task AnswerAsync(QuestionId id, Outcome outcome, string words, Actor by, CancellationToken ct, string? tier = null) =>
        Changed(() => questions.AnswerAsync(id, outcome, words, by, tier, ct));

    public IAsyncEnumerable<QuestionAnswer> Answers(string asker, CancellationToken ct) => questions.Answers(asker, ct);

    /// <summary>The cast row of a role at a place, as the set-up shows it.</summary>
    public CastSeat Seat(string role, string place) => questions.Casting.Seat(role, place);

    /// <summary>Writes the cast row of a role at a place in the home's `casting.json` (agent, and an account id or `any`), or removes it where no agent is given.</summary>
    public void Cast(string place, string role, string? agent, string? account) => questions.Casting.Write(place, role, agent, account);

    public Verdict Judge(Act act) => policy.Judge(act);

    public Task<Proposal> ProposeAsync(IReadOnlyList<RiskRow> rows, CancellationToken ct) => Task.FromResult(policy.Propose(rows));

    public Task AcceptAsync(string proposalId, string digest, Actor by, CancellationToken ct) =>
        policy.AcceptAsync(proposalId, digest, by, ct);

    /// <summary>The owner's press on a question's row: the window's own pipe, yes as pass, no as refused.</summary>
    async Task<Words?> PressQuestion(Row row, Press press, CancellationToken ct)
    {
        if (press.Verb is not ("yes" or "no")) return WorkWords.Say(WorkWords.RefusedVerb);   // never read as a "no"
        try
        {
            await AnswerAsync(new QuestionId(row.Id["question/".Length..]), press.Verb == "yes" ? Outcome.Pass : Outcome.Refused, press.Verb,
                actors.Owner, ct);
            return null;
        }
        catch (WorkRefusedException e) { return e.Reason; }
    }

    /// <summary>The holder of a role at a place, else null: what Delivery and Lines ask before they put a question to one.</summary>
    internal Holder? HolderOf(string role, string place) => questions.Walk(role, place).Holder;

    /// <summary>The titles of every quest published: what a new title may not repeat.</summary>
    internal IReadOnlyList<string> QuestTitles() => [.. ledger.Quests().Select(q => q.Title)];

    async Task<T> Changed<T>(Func<Task<T>> write)
    {
        var result = await write();
        asks.Refresh();
        quests.Refresh();
        questionRows.Refresh();
        return result;
    }

    Task<T> Changed<T>(Func<T> write) => Changed(() => Task.FromResult(write()));

    async Task Changed(Func<Task> write) => await Changed<object?>(async () => { await write(); return null; });
}
