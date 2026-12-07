using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>One fact of the ledger: `said` (Id, Words, By), `opened` (Session, Said, Repo, Title, Brief, From: the session whose part this is, and By) or `exited` (Session, By, then Landed
/// as `line@tip`, or Reason, or neither: nothing to land).</summary>
sealed record LedgerFact(string Type, string? Id = null, string? Words = null, string? By = null, string? Session = null, string? Said = null, string? Repo = null,
    string? Title = null, string? Brief = null, string? From = null, string? Landed = null, string? Reason = null);

sealed record SaidState(string Id, string Words, string By, long Version, DateTimeOffset Since);

/// <summary>A session as the ledger folds it: open from `opened` until `exited`.</summary>
sealed record SessionState(string Id, string Said, string Repo, string Title, string Brief, string? From, bool Exited, string? Landed, string? Reason, long Version, DateTimeOffset Since, DateTimeOffset Opened);

/// <summary>What was said, the sessions opened for it and how each exited, as one fact log; every state is a fold. A write is read, judged and appended under the log's lock, so
/// two writers (of any process) meet one answer.</summary>
sealed class Ledger
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    readonly FileStore locks;
    readonly FactLog<LedgerFact> log;

    public Ledger(string home, TimeProvider clock)
    {
        locks = new FileStore(home);
        log = new FactLog<LedgerFact>(home, "ledger", clock);
    }

    public IReadOnlyList<SessionState> Sessions() => Fold(log.Read()).Sessions;

    public IReadOnlyList<SaidState> Saids() => Read().Saids;

    /// <summary>Both folds from one read of the log; a said's version rises with its own fact and every fact of its sessions.</summary>
    public (IReadOnlyList<SaidState> Saids, IReadOnlyList<SessionState> Sessions) Read() => Fold(log.Read());

    public SaidId Say(string words, string by)
    {
        if (string.IsNullOrWhiteSpace(words)) throw WorkWords.Refuse("what is said has words", WorkWords.RefusedEmpty);
        var id = "a-" + Guid.NewGuid().ToString("N")[..8];
        log.Append(new LedgerFact("said", Id: id, Words: words, By: by));
        return new SaidId(id);
    }

    /// <summary>A session for the said. Where <paramref name="from"/> is given it is a part that session asked, of that session's said where the ledger holds it, else of the one the caller passes; the same part asked again (from that
    /// session, of that repository, under that title) is the one it opened.</summary>
    public async Task<SessionId> OpenAsync(SaidId? said, string repo, string title, string brief, string by, CancellationToken ct, SessionId? from = null)
    {
        using var _ = await locks.LockAsync("ledger", Wait, ct);
        if (from is not null && Sessions().FirstOrDefault(s => s.Id == from.Value) is { } row) said = new SaidId(row.Said);   // the asker's said where it has a row; a caller with none (a role outside any session) brings its own
        var saids = Read().Saids;
        var found = saids.FirstOrDefault(s => s.Id == said?.Value) ?? throw WorkWords.Refuse($"nothing said as {said?.Value}", WorkWords.RefusedAsk);
        if (string.IsNullOrWhiteSpace(title)) throw WorkWords.Refuse("a session has a title", WorkWords.RefusedEmpty);
        if (from is not null && PartOf(from, repo, title, found.Id) is { } there) return there;
        var id = "s-" + Guid.NewGuid().ToString("N")[..8];
        log.Append(new LedgerFact("opened", By: by, Session: id, Said: found.Id, Repo: repo, Title: title.Trim(), Brief: brief, From: from?.Value));
        return new SessionId(id);
    }

    /// <summary>The part <paramref name="from"/> asked of the repository under this title in this said (a later turn's same title is a new part), else null; refused where the repository is that of a session up the chain of asks
    /// from <paramref name="from"/> (its own included): the part would close a cycle back into a session that asked it.</summary>
    public SessionId? PartOf(SessionId from, string repo, string title, string? said)
    {
        var all = Sessions();
        for (var s = all.FirstOrDefault(x => x.Id == from.Value); s is not null; s = s.From is null ? null : all.FirstOrDefault(x => x.Id == s.From))
            if (s.Repo == repo) throw WorkWords.Refuse($"asking {repo} would close a cycle: {s.Title} was asked from there", WorkRefusedException.Cycle);
        return said is not null && all.FirstOrDefault(s => s.From == from.Value && s.Repo == repo && Same(s.Title, title) && s.Said == said) is { } there ? new SessionId(there.Id) : null;
    }

    internal static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    const int TitleCap = 80;

    /// <summary>The words' first line that has words, bound by its width (a Han, kana, Hangul or full-width character counts two): past it, cut at the last word that ends in the
    /// bound's second half, else at the bound itself (never inside a surrogate pair), with an ellipsis. A title names nothing: the session's id does.</summary>
    internal static string TitleOf(string words)
    {
        var title = words.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        static int Width(char c) => c is (>= 'ᄀ' and <= 'ᅟ') or (>= '⺀' and <= '꓏') or (>= '가' and <= '힣') or (>= '豈' and <= '﫿') or (>= '︰' and <= '﹏') or (>= '！' and <= '｠') or (>= '￠' and <= '￦') ? 2 : 1;
        var (at, width) = (0, 0);
        while (at < title.Length && width + Width(title[at]) <= TitleCap) width += Width(title[at++]);
        if (at == title.Length) return title;
        if (char.IsHighSurrogate(title[at - 1])) at--;
        var space = title.LastIndexOf(' ', at - 1);
        return title[..(space > at / 2 ? space : at)].TrimEnd() + "…";
    }

    /// <summary>The exit of an open session: landed (`line@tip`), or a reason, or neither (nothing to land). The same exit again is the one already written; a different one
    /// is refused, as is a landed reference an earlier exit holds.</summary>
    public async Task ExitAsync(SessionId session, string? landed, string? reason, string by, CancellationToken ct)
    {
        using var _ = await locks.LockAsync("ledger", Wait, ct);
        var found = Find(session);
        if (landed is not null && reason is not null) throw WorkWords.Refuse("an exit is landed or given up, never both", WorkWords.RefusedWord);
        if (found.Exited)
        {
            if (found.Landed == landed && found.Reason == reason) return;
            throw WorkWords.Refuse($"{session.Value} has exited", WorkWords.RefusedClosed);
        }
        if (landed is not null)
        {
            var at = landed.IndexOf('@');
            if (at <= 0 || at == landed.Length - 1 || landed.Any(char.IsWhiteSpace)) throw WorkWords.Refuse("only a line at a tip, as `line@tip`, exits a session as landed", WorkWords.RefusedWord);
            if (Sessions().Any(s => s.Landed == landed)) throw WorkWords.Refuse("this landing already exited a session", WorkWords.RefusedWord);
        }
        if (reason is not null && string.IsNullOrWhiteSpace(reason)) throw WorkWords.Refuse("an exit for a reason gives it", WorkWords.RefusedReason);
        log.Append(new LedgerFact("exited", By: by, Session: session.Value, Landed: landed, Reason: reason));
    }

    SessionState Find(SessionId session) =>
        Sessions().FirstOrDefault(s => s.Id == session.Value) ?? throw WorkWords.Refuse($"no session {session.Value}", WorkWords.RefusedSession);

    /// <summary>Said, then opened under it, then exited once: a fact out of that order changes nothing.</summary>
    static (List<SaidState> Saids, List<SessionState> Sessions) Fold(IReadOnlyList<(long Seq, DateTimeOffset At, LedgerFact Fact)> facts)
    {
        var saids = new List<SaidState>();
        var sessions = new List<SessionState>();
        foreach (var (seq, at, f) in facts)
        {
            if (f is { Type: "said", Id: { } id } && saids.All(s => s.Id != id)) saids.Add(new SaidState(id, f.Words ?? "", f.By ?? "", seq, at));
            else if (f is { Type: "opened", Session: { } session, Said: { } said } && sessions.All(s => s.Id != session) && saids.Any(s => s.Id == said))
                sessions.Add(new SessionState(session, said, f.Repo!, f.Title!, f.Brief ?? "", f.From, false, null, null, seq, at, at));
            else if (f is { Type: "exited", Session: { } exit } && sessions.FindIndex(s => s.Id == exit) is var i and >= 0 && !sessions[i].Exited)
                sessions[i] = sessions[i] with { Exited = true, Landed = f.Landed, Reason = f.Reason, Version = seq, Since = at };
            else continue;
            var touched = f.Type == "said" ? f.Id : f.Said ?? sessions.First(s => s.Id == f.Session).Said;
            saids = [.. saids.Select(s => s.Id == touched ? s with { Version = seq } : s)];
        }
        return (saids, sessions);
    }
}
