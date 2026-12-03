using Daoris.Kernel;

namespace Daoris.Work;

public enum Phase { Open, Taken, Done, Declined }

sealed record AskFact(string Type, string Ask, string Words, IReadOnlyList<Requirement> Requirements);
/// <summary>A `published` fact with Who is a part published already taken by Who, From the quest whose session asked it.</summary>
sealed record QuestFact(string Type, string Quest, string? Ask = null, string? Repo = null, string? Title = null, string? Brief = null,
    string? Who = null, string? Witness = null, string? Reason = null, string? From = null);

sealed record AskState(string Id, string Words, IReadOnlyList<Requirement> Requirements, long Version, DateTimeOffset Since);
sealed record QuestState(string Id, string Ask, string Repo, string Title, string Brief, Phase Phase, string? Taker, string? Witness,
    string? Reason, long Version, DateTimeOffset Since, string? From = null);

/// <summary>Asks and quests as two fact logs; every state is a fold. A write is read, judged and appended under the log's lock, so
/// two takers (of any process) meet one answer.</summary>
sealed class Ledger
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    readonly FileStore locks;
    readonly FactLog<AskFact> asks;
    readonly FactLog<QuestFact> quests;

    public Ledger(string home, IClock clock)
    {
        locks = new FileStore(home);
        asks = new FactLog<AskFact>(home, "asks", clock);
        quests = new FactLog<QuestFact>(home, "quests", clock);
    }

    public IReadOnlyList<QuestState> Quests() => Fold(quests.Read());

    public IReadOnlyList<AskState> Asks() => Read().Asks;

    /// <summary>Both folds from one read of each log: the asks (an ask's version rises with its own fact and every fact of its quests) and the quests, as published.</summary>
    public (IReadOnlyList<AskState> Asks, IReadOnlyList<QuestState> Quests) Read()
    {
        var facts = quests.Read();
        var folded = Fold(facts);
        var askOf = folded.ToDictionary(q => q.Id, q => q.Ask);
        var moves = facts.GroupBy(e => askOf[e.Fact.Quest]).ToDictionary(g => g.Key, g => g.Count());
        return (asks.Read().Select(e => new AskState(e.Fact.Ask, e.Fact.Words, e.Fact.Requirements, e.Seq + moves.GetValueOrDefault(e.Fact.Ask), e.At)).ToList(), folded);
    }

    public AskId Ask(string words, IReadOnlyList<Requirement> requirements)
    {
        if (string.IsNullOrWhiteSpace(words)) throw WorkWords.Refuse("an ask has no words", WorkWords.RefusedEmpty);
        var id = "a-" + Guid.NewGuid().ToString("N")[..8];
        asks.Append(new AskFact("asked", id, words, requirements));
        return new AskId(id);
    }

    /// <summary>A quest under the ask. Where <paramref name="from"/> is given it is a part that quest's session asked, published taken by <paramref name="taker"/> in the
    /// same write, so a start a host's end cut short finds it held; the same part asked again (from that quest, of that repository, under that title) is the one it
    /// published.</summary>
    public async Task<SessionId> PublishAsync(AskId? ask, string repo, string title, string brief, CancellationToken ct, SessionId? from = null, string? taker = null)
    {
        using var _ = await locks.LockAsync("quests", Wait, ct);
        if (from is not null) ask = new AskId(Find(from).Ask);   // a part is of its asker's ask, its brief carrying that ask's requirements
        var found = asks.Read().FirstOrDefault(e => e.Fact.Ask == ask?.Value).Fact ?? throw WorkWords.Refuse($"no ask {ask?.Value}", WorkWords.RefusedAsk);
        if ((from is null ? Titled(title) : PartOf(from, repo, title)) is { } there) return there;
        if (from is not null) brief = Briefed(brief, found.Requirements);
        var id = "s-" + Guid.NewGuid().ToString("N")[..8];
        quests.Append(new QuestFact("published", id, found.Ask, repo, title.Trim(), brief, Who: taker, From: from?.Value));
        return new SessionId(id);
    }

    /// <summary>The part <paramref name="from"/> asked of the repository under this title, else null; refused where the repository is that of a quest up the chain of asks
    /// from <paramref name="from"/> (its own included): the part would close a cycle back into a session that asked it. Refused (`title`) where another quest holds the title.</summary>
    public SessionId? PartOf(SessionId from, string repo, string title)
    {
        var all = Quests();
        for (var q = all.FirstOrDefault(x => x.Id == from.Value); q is not null; q = q.From is null ? null : all.FirstOrDefault(x => x.Id == q.From))
            if (q.Repo == repo) throw WorkWords.Refuse($"asking {repo} would close a cycle: {q.Title} was asked from there", WorkRefusedException.Cycle);
        return all.FirstOrDefault(q => q.From == from.Value && q.Repo == repo && Same(q.Title, title)) is { } there ? new SessionId(there.Id) : Titled(title);
    }

    internal static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Refuses a title that is empty or already a quest's; null otherwise.</summary>
    SessionId? Titled(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) throw WorkWords.Refuse("a quest has a title", WorkWords.RefusedEmpty);
        if (Quests().Any(q => Same(q.Title, title))) throw WorkWords.Refuse($"'{title.Trim()}' is already a quest", WorkWords.RefusedTitle);
        return null;
    }

    /// <summary>A quest's brief with what the owner requires of its ask, the one form every quest of an ask carries.</summary>
    public static string Briefed(string brief, IReadOnlyList<Requirement> requirements) =>
        $"{brief}\n\nWhat the owner requires:\n{string.Join('\n', requirements.Select(r => "- " + r.Words + (r.Shows is null ? "" : " (shows: " + r.Shows + ")")))}";

    public async Task<bool> TakeAsync(SessionId quest, string taker, CancellationToken ct)
    {
        using var _ = await locks.LockAsync("quests", Wait, ct);
        var found = Find(quest);
        if (found.Phase == Phase.Taken && found.Taker == taker) return true;   // the taker holds it: a start heard again goes on with it
        if (found.Phase != Phase.Open) return false;
        quests.Append(new QuestFact("taken", quest.Value, Who: taker));
        return true;
    }

    public async Task CloseAsync(SessionId quest, Closing closing, CancellationToken ct)
    {
        using var _ = await locks.LockAsync("quests", Wait, ct);
        var phase = Find(quest).Phase;
        if (phase is Phase.Done or Phase.Declined) throw WorkWords.Refuse($"{quest.Value} is closed", WorkWords.RefusedClosed);
        switch (closing)
        {
            case Closing.Done done:
                if (phase != Phase.Taken) throw WorkWords.Refuse($"{quest.Value} is not taken", WorkWords.RefusedState);
                var w = done.Witness;
                if (w.Answer != Landing.Landed || w.Session != quest || string.IsNullOrWhiteSpace(w.Line) || string.IsNullOrWhiteSpace(w.Tip))
                    throw WorkWords.Refuse("only a landed witness bound to this quest, with its line and tip, closes it as done", WorkWords.RefusedWord);
                var key = $"{w.Line}@{w.Tip}";
                if (Quests().Any(q => q.Witness == key)) throw WorkWords.Refuse("this witness already closed a quest", WorkWords.RefusedWord);
                quests.Append(new QuestFact("done", quest.Value, Witness: key));
                break;
            case Closing.Unchanged:
                if (phase != Phase.Taken) throw WorkWords.Refuse($"{quest.Value} is not taken", WorkWords.RefusedState);
                quests.Append(new QuestFact("done", quest.Value));   // no witness: nothing landed
                break;
            case Closing.Declined declined:
                if (string.IsNullOrWhiteSpace(declined.Reason)) throw WorkWords.Refuse("a decline gives a reason", WorkWords.RefusedReason);
                quests.Append(new QuestFact("declined", quest.Value, Reason: declined.Reason));
                break;
            default: throw WorkWords.Refuse("not a close", WorkWords.RefusedWord);
        }
    }

    QuestState Find(SessionId quest) =>
        Quests().FirstOrDefault(q => q.Id == quest.Value) ?? throw WorkWords.Refuse($"no quest {quest.Value}", WorkWords.RefusedQuest);

    /// <summary>Open, then Taken only from Open, then a close from Open or Taken only; a fact out of that order changes nothing.</summary>
    static List<QuestState> Fold(IReadOnlyList<(long Seq, DateTimeOffset At, QuestFact Fact)> facts)
    {
        var states = new List<QuestState>();
        foreach (var (seq, at, f) in facts)
        {
            var i = states.FindIndex(q => q.Id == f.Quest);
            if (f.Type == "published" && i < 0)
                states.Add(new QuestState(f.Quest, f.Ask!, f.Repo!, f.Title!, f.Brief ?? "", f.Who is null ? Phase.Open : Phase.Taken, f.Who, null, null, seq, at, f.From));
            else if (i >= 0 && states[i] is var q)
                states[i] = (f.Type, q.Phase) switch
                {
                    ("taken", Phase.Open) => q with { Phase = Phase.Taken, Taker = f.Who, Version = seq, Since = at },
                    ("done", Phase.Taken) => q with { Phase = Phase.Done, Witness = f.Witness, Version = seq, Since = at },
                    ("declined", Phase.Open or Phase.Taken) => q with { Phase = Phase.Declined, Reason = f.Reason, Version = seq, Since = at },
                    _ => q,
                };
        }
        return states;
    }
}
