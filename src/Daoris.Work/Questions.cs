using System.Security.Cryptography;
using System.Text;
using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>Held: `role` (a holder was cast), `owner` (the question was theirs) or `exit` (nobody could answer: the notice, whole,
/// is this fact).</summary>
sealed record QuestionFact(string Type, string Id, string? Key = null, Question? Asked = null, string? Held = null, Holder? Holder = null,
    IReadOnlyList<string>? Tried = null, Outcome? Outcome = null, string? Words = null, string? By = null, string? Tier = null);

sealed record QuestionState(string Id, string Key, Question Asked, string Held, Holder? Holder, IReadOnlyList<string> Tried, QuestionAnswer? Answer,
    long Version, DateTimeOffset Since);

/// <summary>Questions as one fact log under the home; every state is a fold. A question is told to its party once: asking the same
/// words again while they wait returns the same question, so a restart never repeats a notice.</summary>
sealed class Questions
{
    readonly FileStore locks;
    readonly FactLog<QuestionFact> log;
    readonly Casting casting;
    TaskCompletionSource changed = New();

    public Questions(string home, IClock clock)
    {
        locks = new FileStore(home);
        log = new FactLog<QuestionFact>(home, "questions", clock);
        casting = new Casting(home);
    }

    public Casting Casting => casting;

    static TaskCompletionSource New() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public IReadOnlyList<QuestionState> States()
    {
        var states = new List<QuestionState>();
        foreach (var (seq, at, f) in log.Read())
        {
            var i = states.FindIndex(q => q.Id == f.Id);
            if (f.Type == "asked" && i < 0)
                states.Add(new QuestionState(f.Id, f.Key!, f.Asked!, f.Held!, f.Holder, f.Tried ?? [], null, seq, at));
            else if (f.Type == "answered" && i >= 0 && states[i].Answer is null)
                states[i] = states[i] with { Answer = new QuestionAnswer(new QuestionId(f.Id), f.Outcome!.Value, f.Words!, f.By!, f.Tier!), Version = seq };
        }
        return states;
    }

    public async Task<QuestionId> AskAsync(Question question, CancellationToken ct)
    {
        question.Check();
        var place = string.IsNullOrWhiteSpace(question.Subject) ? "machine" : question.Subject;
        using var _ = await locks.LockAsync("questions", TimeSpan.FromSeconds(30), ct);
        var key = Key(question, place);
        if (States().LastOrDefault(q => q.Key == key) is { Answer: null } waiting) return new QuestionId(waiting.Id);

        var id = "n-" + Guid.NewGuid().ToString("N")[..8];
        if (question.ToOwner) log.Append(new QuestionFact("asked", id, key, question, "owner"));
        else
        {
            var (holder, tried) = casting.Walk(question.Role!, place);
            log.Append(new QuestionFact("asked", id, key, question, holder is null ? "exit" : "role", holder, tried));
        }
        Notify();
        return new QuestionId(id);
    }

    public async Task AnswerAsync(QuestionId id, Outcome outcome, string words, Channel channel, CancellationToken ct)
    {
        using var _ = await locks.LockAsync("questions", TimeSpan.FromSeconds(30), ct);
        var q = States().FirstOrDefault(s => s.Id == id.Value) ?? throw WorkWords.Refuse($"no question {id.Value}", WorkWords.RefusedQuestion);
        if (q.Answer is not null) throw WorkWords.Refuse($"{id.Value} is answered", WorkWords.RefusedAnswered);
        if (q.Held != "role" && !channel.IsOwner) throw WorkWords.Refuse("only the owner's channel answers this", WorkWords.RefusedOwnerOnly);
        if (!channel.IsOwner && (channel.Who == q.Asked.Asker || channel.Lineage?.Contains(q.Asked.Asker) == true))
            throw WorkWords.Refuse("the asker and its lineage do not answer their own question", WorkWords.RefusedOwnWork);
        log.Append(new QuestionFact("answered", id.Value, Outcome: outcome, Words: words, By: channel.Who, Tier: channel.IsOwner ? "owner" : q.Holder?.Agent ?? "agent"));
        Notify();
    }

    /// <summary>The asker's answers: those already given in order, then each as it comes; another process's answer is seen at the next
    /// look, within a moment.</summary>
    public async IAsyncEnumerable<QuestionAnswer> Answers(string asker, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var seen = new HashSet<string>();
        while (!ct.IsCancellationRequested)
        {
            var signal = changed.Task;
            foreach (var q in States().Where(q => q.Asked.Asker == asker && q.Answer is not null && seen.Add(q.Id)).OrderBy(q => q.Version))
                yield return q.Answer!;
            try { await Task.WhenAny(signal, Task.Delay(250, ct)); }
            catch (OperationCanceledException) { yield break; }
        }
    }

    void Notify() => Interlocked.Exchange(ref changed, New()).SetResult();

    static string Key(Question q, string place) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{q.Asker}\n{q.Role}\n{q.ToOwner}\n{place}\n{q.What}")))[..16];
}
