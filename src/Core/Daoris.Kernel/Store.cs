using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using static SQLitePCL.raw;

namespace Daoris.Kernel;

/// <summary>A decision as the record keeps it: the message it is about, when, its outcome (`allowed`, `scheduled`, `held`, `released`, `fired`, `refused`,
/// `denied`, `timed_out`, `cancelled`, `late`, `unread`, `ambiguous`, `taken`, `started`, `given_back`, `finished`, `interrupted`), the conditions that decided,
/// what a waiting message's ask already approved, why, what a verb made and the read position the gate's admission gave it.</summary>
public sealed record DecisionRow(long Seq, DateTimeOffset At, string Outcome, ImmutableArray<long> By, string? Approved = null, string? Error = null,
    long? Made = null, long? Pos = null);

/// <summary>A message waiting in a reading, by its read position: how many times it was taken and given back, and when it may be read again (a give-back's
/// time). Taken, it leaves its reading for its take. A group's message given back is a row of its table of what it gave back in the record; what is about a
/// consumer is in memory only.</summary>
public sealed record Row(long Seq, int Attempts = 0, DateTimeOffset? NextAt = null);

/// <summary>A request not yet ended: its maker (none where it is the kernel's ask); the consumer it is about, if any; its read position; by when it must be
/// taken; for an ask, the message it holds, the rules it asks, each with the level of the chain it stood at, and the levels no rule allowed; and whether a
/// take holds it. The deadline stops until the last take goes back. Committing a forward retires that deadline.</summary>
public sealed record OpenRequest(long Seq, long? Maker, long? About, long Pos, string Subject, DateTimeOffset Deadline, long? Holds = null,
    ImmutableArray<(long Rule, long Level)> Asking = default, ImmutableArray<long> Lacking = default, bool Taken = false, bool Keyed = false,
    bool WatchEnd = false, string? Revision = null)
{
    /// <summary>What it asks for, which its refusal names when no group is left to read it.</summary>
    public required string Kind { get; init; }
    internal bool Watched => Holds is not null || WatchEnd;
}

/// <summary>What one batch writes, in one transaction: the facts (messages and decisions) and the kernel's state beside them; and, in memory only for the
/// loop once the batch is in the record, the calls it ended, the takes whose tokens fire and the takes it ended.</summary>
public sealed class Changes
{
    public List<(long Consumer, Answer Answer)> Answers { get; } = [];
    public List<long> Fired { get; } = [];
    /// <summary>The takes the batch made, started, held across an open and ended.</summary>
    public List<Take> Taken { get; } = [];
    public List<long> Started { get; } = [];
    public List<Take> Held { get; } = [];
    internal Dictionary<long, Take> Resumed { get; } = [];
    public List<Take> Untaken { get; } = [];
    public HashSet<long> GivenBack { get; } = [];
    public List<Stored> Messages { get; } = [];
    public List<DecisionRow> Decisions { get; } = [];
    public List<OpenRequest> Opened { get; } = [];
    public Dictionary<long, Answer> Closed { get; } = [];
    /// <summary>The held messages that went to an interceptor, each with its group, or none where it left one; and the messages an interceptor changed, each
    /// with the message that carries its new content.</summary>
    public List<(long Seq, string? Group)> Offers { get; } = [];
    public List<(long Seq, long Change)> Amended { get; } = [];
    public List<Consumer> Consumers { get; } = [];
    public List<Condition> Conditions { get; } = [];
    public long LastCondition { get; internal set; }
    public List<(long Id, DateTimeOffset At)> Retired { get; } = [];
    /// <summary>The groups written, each by its name, or none where it ended.</summary>
    public List<(string Name, Group? Group)> Groups { get; } = [];
    /// <summary>The groups' tables of what they gave back, in the order the batch changed them: a row put back, or none where it went.</summary>
    public List<(string Group, long Pos, Row? Row)> Rows { get; } = [];

    public bool Empty => LastCondition == 0 && Messages.Count + Decisions.Count + Opened.Count + Closed.Count
        + Consumers.Count + Conditions.Count + Retired.Count + Groups.Count + Rows.Count + Started.Count + Held.Count + Offers.Count + Amended.Count == 0
        && !Taken.Any(t => t.Recorded) && !Untaken.Any(t => t.Recorded);

    public void Add(Changes other)
    {
        LastCondition = Math.Max(LastCondition, other.LastCondition);
        Messages.AddRange(other.Messages); Decisions.AddRange(other.Decisions); Opened.AddRange(other.Opened);
        foreach (var (seq, ending) in other.Closed) Closed.Add(seq, ending);
        Consumers.AddRange(other.Consumers); Conditions.AddRange(other.Conditions); Retired.AddRange(other.Retired); Groups.AddRange(other.Groups);
        Rows.AddRange(other.Rows); Answers.AddRange(other.Answers); Fired.AddRange(other.Fired);
        Taken.AddRange(other.Taken);
        Started.AddRange(other.Started);
        Held.AddRange(other.Held);
        Offers.AddRange(other.Offers);
        Amended.AddRange(other.Amended);
        foreach (var (verb, take) in other.Resumed) Resumed.Add(verb, take);
        Untaken.AddRange(other.Untaken);
        GivenBack.UnionWith(other.GivenBack);
    }
}

/// <summary>Everything the kernel holds in memory, read at its open: the groups' takes and what they gave back, the admitted broadcasts after the lowest
/// taking cursor (none a request that ended), and what waits, with what its asks approved.</summary>
public sealed record Loaded(long LastSeq, long LastConsumer, long LastCondition, long LastPos, long LastTake, IReadOnlyList<Consumer> Consumers,
    IReadOnlyList<Condition> Conditions, IReadOnlyList<Group> Groups, IReadOnlyList<OpenRequest> Requests, IReadOnlyList<Take> Takes,
    IReadOnlyList<(string Group, long Pos, Row Row)> Rows, IReadOnlyList<(long Pos, long Seq, string Kind)> Admitted,
    IReadOnlyList<(Stored Message, string? Approved)> Waiting, IReadOnlyList<(long Seq, string Group)> Offers);

/// <summary>The record's port: the facts and the kernel's state, one batch a transaction, and a message read back by its seq. Searching and folding the
/// record is a service's, outside the kernel.</summary>
public interface IStore : IDisposable
{
    /// <summary>Whether a failed write may succeed if the caller repeats it after backoff.</summary>
    bool IsTransient(Exception failure);
    Loaded Load();
    /// <summary>Admitted broadcasts in (after, through] in read order, including ended requests.</summary>
    IReadOnlyList<(long Pos, long Seq, string Kind)> Broadcasts(long after, long through);
    /// <summary>One subject through the watch boundary, including a kind whose body can link other subjects.</summary>
    IReadOnlyList<(long Pos, Stored Message)> Broadcasts(string subject, string links, long through);
    /// <summary>Writes the whole batch, or throws and writes nothing.</summary>
    void Commit(Changes changes);
    Sent? Find(string key);
    Answer? Ending(long seq);
    IRequestHistory History { get; }
    /// <summary>A message with the content it was admitted with, which an interceptor may have changed, and what its sender wrote
    /// (<see cref="Stored.Written"/>).</summary>
    Stored? Get(long seq);
}

public sealed class EarlierBuildException() : InvalidOperationException("An earlier build wrote this home. Keep it for that build and choose a new home for this one.");

/// <summary>The record on SQLite (design 52): one database, WAL, every commit synced; messages and decisions append-only (triggers refuse a change), the kernel's
/// state in tables beside them changed only in the transaction of the message that changes it. One connection, its use serialised, holding the database
/// exclusively: one record has one kernel. `:memory:` for a test, a file in the home else.</summary>
public sealed partial class SqliteStore : IStore
{
    public bool IsTransient(Exception failure) => failure is IOException or TimeoutException
        or SqliteException { SqliteErrorCode: SQLITE_BUSY or SQLITE_LOCKED };

    /// <summary>The number of the one shape this build keeps a record in.</summary>
    public const int Version = 47;
    readonly SqliteConnection db;
    SqliteCommand? get;
    readonly Lock use = new();
    public IRequestHistory History { get; }

    public SqliteStore(string path) : this(path, Version) { }

    /// <summary>The number of the shape a record is kept in, as its file says: nothing is held, recovered or written, and a program that has it open is not in the way. None where that cannot be read.</summary>
    public static int? VersionAt(string path)
    {
        var parts = path.Replace(Path.DirectorySeparatorChar, '/').Split('/').Select(Uri.EscapeDataString);
        var address = $"file://{(path[0] == Path.DirectorySeparatorChar ? "" : "/")}{string.Join('/', parts)}?immutable=1";
        try
        {
            using var file = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = address, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            file.Open();
            using var ask = file.CreateCommand();
            ask.CommandText = "SELECT value FROM meta WHERE key='version'";
            return int.TryParse(ask.ExecuteScalar() as string, out var version) ? version : null;
        }
        catch (SqliteException) { return null; }
    }

    SqliteStore(string path, int oldest)
    {
        History = new HistorySource(this);
        db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, DefaultTimeout = 1 }.ToString());
        try
        {
            db.Open();
            Run("PRAGMA locking_mode=EXCLUSIVE;");
            if (Scalar("SELECT 1 FROM sqlite_master WHERE type='table' AND name='meta'") is not null)
            {
                var version = Convert.ToInt32(Scalar("SELECT value FROM meta WHERE key='version'"));
                if (version < oldest && oldest == Version) throw new EarlierBuildException();
                if (version < oldest || version > Version)
                    throw new InvalidOperationException($"the record is version {version}; this kernel reads {(oldest == Version ? "" : $"{oldest} to ")}{Version}");
            }
            else if (oldest < Version) throw new InvalidOperationException($"there is no record at {path}");
            // Hold exclusively from the first write. Refuse incompatible
            // records before changing journal mode or creating any tables.
            Run("PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL;");
            Run(Schema);
            Run($"INSERT OR IGNORE INTO meta(key, value) VALUES ('version', '{Version}')");
            Run("BEGIN IMMEDIATE; COMMIT;");
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    const string Schema = """
        CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS messages (seq INTEGER PRIMARY KEY, at INTEGER NOT NULL, kind TEXT NOT NULL, sender INTEGER,
          about INTEGER, subject TEXT NOT NULL, re INTEGER, request INTEGER NOT NULL, deadline INTEGER, due INTEGER,
          attrs TEXT NOT NULL, text TEXT, body TEXT NOT NULL, key TEXT);
        CREATE TABLE IF NOT EXISTS decisions (id INTEGER PRIMARY KEY AUTOINCREMENT, seq INTEGER NOT NULL, at INTEGER NOT NULL, outcome TEXT NOT NULL,
          by TEXT NOT NULL, approved TEXT, error TEXT, made INTEGER, pos INTEGER);
        CREATE TRIGGER IF NOT EXISTS messages_kept BEFORE UPDATE ON messages BEGIN SELECT RAISE(ABORT, 'the record is append-only'); END;
        CREATE TRIGGER IF NOT EXISTS messages_stay BEFORE DELETE ON messages BEGIN SELECT RAISE(ABORT, 'the record is append-only'); END;
        CREATE TRIGGER IF NOT EXISTS decisions_kept BEFORE UPDATE ON decisions BEGIN SELECT RAISE(ABORT, 'the record is append-only'); END;
        CREATE TRIGGER IF NOT EXISTS decisions_stay BEFORE DELETE ON decisions BEGIN SELECT RAISE(ABORT, 'the record is append-only'); END;
        CREATE INDEX IF NOT EXISTS messages_subject ON messages(subject, seq);
        CREATE INDEX IF NOT EXISTS messages_sender ON messages(sender, seq);
        CREATE INDEX IF NOT EXISTS messages_kind ON messages(kind, seq);
        CREATE INDEX IF NOT EXISTS messages_re ON messages(re, seq) WHERE re IS NOT NULL;
        CREATE INDEX IF NOT EXISTS messages_at ON messages(at);
        CREATE INDEX IF NOT EXISTS decisions_seq ON decisions(seq);
        CREATE UNIQUE INDEX IF NOT EXISTS decisions_pos ON decisions(pos) WHERE pos IS NOT NULL;
        CREATE UNIQUE INDEX IF NOT EXISTS messages_key ON messages(key) WHERE key IS NOT NULL;
        CREATE INDEX IF NOT EXISTS messages_due ON messages(due) WHERE due IS NOT NULL;
        CREATE TABLE IF NOT EXISTS consumers (id INTEGER PRIMARY KEY, parent INTEGER, attrs TEXT NOT NULL, started INTEGER NOT NULL, ended INTEGER);
        CREATE TABLE IF NOT EXISTS conditions (id INTEGER PRIMARY KEY, effect TEXT NOT NULL, match TEXT NOT NULL,
          answers INTEGER, expires INTEGER, ask_for INTEGER, origin TEXT, set_by INTEGER, retired INTEGER);
        CREATE TABLE IF NOT EXISTS groups (name TEXT PRIMARY KEY, kinds TEXT NOT NULL, watches INTEGER NOT NULL, from_start INTEGER NOT NULL,
          lim INTEGER NOT NULL, lease INTEGER NOT NULL, start_at_commit INTEGER NOT NULL, cursor INTEGER, intercepts INTEGER NOT NULL, declarer INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS requests (seq INTEGER PRIMARY KEY, asker INTEGER, about INTEGER, pos INTEGER NOT NULL, subject TEXT NOT NULL,
          deadline INTEGER NOT NULL, holds INTEGER, asking TEXT NOT NULL, lacking TEXT NOT NULL, taken INTEGER NOT NULL, revision TEXT);
        CREATE TABLE IF NOT EXISTS endings (seq INTEGER PRIMARY KEY, reply INTEGER, word TEXT, reason TEXT, made INTEGER,
          CHECK ((reply IS NULL) <> (word IS NULL)));
        CREATE TABLE IF NOT EXISTS takes (receipt INTEGER PRIMARY KEY, grp TEXT, pos INTEGER NOT NULL, seq INTEGER NOT NULL, attempt INTEGER NOT NULL,
          taker INTEGER NOT NULL, until INTEGER NOT NULL, started INTEGER NOT NULL);
        CREATE INDEX IF NOT EXISTS takes_seq ON takes(seq);
        CREATE TABLE IF NOT EXISTS given_back (grp TEXT NOT NULL, pos INTEGER NOT NULL, seq INTEGER NOT NULL, attempts INTEGER NOT NULL, retry INTEGER,
          PRIMARY KEY (grp, pos));
        CREATE TABLE IF NOT EXISTS offers (seq INTEGER PRIMARY KEY, grp TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS amended (seq INTEGER PRIMARY KEY, change INTEGER NOT NULL);
        """;

    public Loaded Load()
    {
        lock (use)
        {
            var last = Convert.ToInt64(Scalar("SELECT COALESCE(MAX(seq), 0) FROM messages"));
            var lastConsumer = Convert.ToInt64(Scalar("SELECT COALESCE(MAX(id), 0) FROM consumers"));
            var lastCondition = Convert.ToInt64(Scalar("SELECT COALESCE((SELECT value FROM meta WHERE key='last_condition'), 0)"));
            var lastPos = Convert.ToInt64(Scalar("SELECT COALESCE(MAX(pos), 0) FROM decisions WHERE pos IS NOT NULL"));
            var lastTake = Convert.ToInt64(Scalar("SELECT COALESCE((SELECT value FROM meta WHERE key='last_take'), 0)"));
            var consumers = Rows("SELECT id, parent, attrs, started, ended FROM consumers", r => new Consumer(r.GetInt64(0),
                N(r, 1), Attrs.FromJson(r.GetString(2)), Time(r.GetInt64(3)), T(r, 4)));
            var conditions = Rows("SELECT id, effect, match, answers, expires, ask_for, origin, set_by FROM conditions WHERE retired IS NULL",
                r => new Condition(r.GetInt64(0), Enum.Parse<Effect>(r.GetString(1)), Rules.MatchFromJson(r.GetString(2)))
                {
                    Answers = N(r, 3), Expires = T(r, 4), AskFor = N(r, 5) is { } ms ? TimeSpan.FromMilliseconds(ms) : null, Origin = S(r, 6), SetBy = N(r, 7),
                });
            var groups = Rows("SELECT name, kinds, watches, from_start, lim, lease, start_at_commit, cursor, intercepts, declarer FROM groups",
                r => new Group(r.GetString(0), [.. JsonSerializer.Deserialize<string[]>(r.GetString(1))!], r.GetBoolean(2), r.GetBoolean(3),
                    r.GetInt32(4), TimeSpan.FromMilliseconds(r.GetInt64(5)), r.GetBoolean(6), N(r, 7) ?? 0) { Intercepts = r.GetBoolean(8), Declarer = r.GetInt64(9) });
            var requests = Rows("SELECT r.seq, asker, r.about, pos, r.subject, r.deadline, holds, asking, lacking, taken, m.key IS NOT NULL, COALESCE(c.attrs, m.attrs), r.revision, m.kind "
                + $"FROM requests r JOIN messages m ON m.seq = r.seq {Changed}", r => new OpenRequest(r.GetInt64(0),
                N(r, 1), N(r, 2), r.GetInt64(3), r.GetString(4), Time(r.GetInt64(5)), N(r, 6), [.. JsonSerializer.Deserialize<long[][]>(r.GetString(7))!.Select(p => (p[0], p[1]))],
                [.. JsonSerializer.Deserialize<long[]>(r.GetString(8))!], r.GetBoolean(9), r.GetBoolean(10), Attrs.FromJson(r.GetString(11))["watchEnd"] is Value.Text("true"), S(r, 12)) { Kind = r.GetString(13) });
            var takes = Rows("SELECT t.receipt, t.taker, t.grp, t.pos, t.seq, m.request, t.attempt, t.until, t.started "
                + "FROM takes t JOIN messages m ON m.seq = t.seq",
                r => new Take(r.GetInt64(0), r.GetInt64(1), S(r, 2), r.GetInt64(3), r.GetInt64(4), r.GetBoolean(5),
                    r.GetInt32(6), Time(r.GetInt64(7)), r.GetBoolean(8)));
            var rows = Rows("SELECT grp, pos, seq, attempts, retry FROM given_back", r => (r.GetString(0), r.GetInt64(1), new Row(r.GetInt64(2), (int)r.GetInt64(3), T(r, 4))));
            var admitted = Scalar("SELECT MIN(cursor) FROM groups WHERE watches=0 AND intercepts=0") is long lowest ? Broadcasts(lowest, lastPos, taking: true) : [];
            var offers = Rows("SELECT seq, grp FROM offers", r => (r.GetInt64(0), r.GetString(1)));
            // what waits: a message an open ask or an interceptor holds, and a timer whose last decision scheduled it, with what that decision approved
            const string holds = "SELECT holds FROM requests WHERE holds IS NOT NULL UNION SELECT seq FROM offers";
            var waiting = Rows($"SELECT {Prefixed}, d.approved, m.key IS NOT NULL AND NOT EXISTS (SELECT 1 FROM endings WHERE seq=m.seq) "
                + $"FROM messages m JOIN decisions d ON d.id = (SELECT MAX(id) FROM decisions WHERE seq = m.seq) {Changed} "
                + $"WHERE m.seq IN (SELECT seq FROM messages WHERE due IS NOT NULL UNION {holds}) AND (m.seq IN ({holds}) OR d.outcome = 'scheduled')",
                r => (ReadStored(r) with { KeyPending = r.GetBoolean(15) }, S(r, 14)));
            return new Loaded(last, lastConsumer, lastCondition, lastPos, lastTake, consumers, conditions, groups, requests, takes, rows, admitted, waiting, offers);
        }
    }

    public IReadOnlyList<(long Pos, long Seq, string Kind)> Broadcasts(long after, long through) => Broadcasts(after, through, taking: false);

    public IReadOnlyList<(long Pos, Stored Message)> Broadcasts(string subject, string links, long through)
    {
        lock (use) return Rows($"SELECT {Prefixed}, d.pos FROM decisions d JOIN messages m ON m.seq=d.seq {Changed} "
            + "WHERE d.pos <= $through AND m.about IS NULL AND (m.subject=$subject OR m.kind=$links) ORDER BY d.pos",
            r => (r.GetInt64(14), ReadStored(r)), ("$through", through), ("$subject", subject), ("$links", links));
    }

    List<(long Pos, long Seq, string Kind)> Broadcasts(long after, long through, bool taking)
    {
        lock (use) return Rows("SELECT d.pos, m.seq, m.kind FROM decisions d JOIN messages m ON m.seq = d.seq "
            + "WHERE d.pos > $after AND d.pos <= $through AND m.about IS NULL "
            + (taking ? "AND (m.request = 0 OR m.seq IN (SELECT seq FROM requests)) " : "") + "ORDER BY d.pos",
            r => (r.GetInt64(0), r.GetInt64(1), r.GetString(2)), ("$after", after), ("$through", through));
    }

    public void Commit(Changes c)
    {
        lock (use)
        {
            using var tx = db.BeginTransaction(deferred: false);
            foreach (var m in c.Messages)
                Exec(tx, $"INSERT INTO messages({Columns}) VALUES ($seq,$at,$kind,$sender,$about,$subject,$re,$request,$deadline,$due,$attrs,$text,$body,$key)",
                    ("$seq", m.Seq), ("$at", Ms(m.At)), ("$kind", m.Message.Kind), ("$sender", m.From), ("$about", m.Message.About),
                    ("$subject", m.Message.Subject), ("$re", m.Message.Re), ("$request", m.Message.Request ? 1 : 0),
                    ("$deadline", Ms(m.Message.Deadline)), ("$due", Ms(m.Message.Due)), ("$attrs", m.Message.Attrs.ToJson()), ("$text", m.Message.Text),
                    ("$body", m.Message.Body), ("$key", m.Message.Key));
            foreach (var d in c.Decisions)
                Exec(tx, "INSERT INTO decisions(seq, at, outcome, by, approved, error, made, pos) VALUES ($seq,$at,$outcome,$by,$approved,$error,$made,$pos)",
                    ("$seq", d.Seq), ("$at", Ms(d.At)), ("$outcome", d.Outcome), ("$by", JsonSerializer.Serialize(d.By.IsDefault ? [] : d.By.ToArray())),
                    ("$approved", d.Approved), ("$error", d.Error), ("$made", d.Made), ("$pos", d.Pos));
            foreach (var a in c.Consumers)
                Exec(tx, "INSERT OR REPLACE INTO consumers(id, parent, attrs, started, ended) VALUES ($id,$parent,$attrs,$started,$ended)",
                    ("$id", a.Id), ("$parent", a.Parent), ("$attrs", a.Attrs.ToJson()), ("$started", Ms(a.Started)), ("$ended", Ms(a.Ended)));
            if (c.LastCondition > 0)
                Exec(tx, "INSERT OR REPLACE INTO meta(key, value) VALUES ('last_condition', $n)", ("$n", c.LastCondition));
            foreach (var x in c.Conditions)
                Exec(tx, "INSERT INTO conditions(id, effect, match, answers, expires, ask_for, origin, set_by) VALUES ($id,$effect,$match,$answers,$expires,$ask,$origin,$by)",
                    ("$id", x.Id), ("$effect", x.Effect.ToString()), ("$match", Rules.MatchToJson(x.Match)), ("$answers", x.Answers), ("$expires", Ms(x.Expires)),
                    ("$ask", x.AskFor is { } t ? (long)t.TotalMilliseconds : null), ("$origin", x.Origin), ("$by", x.SetBy));
            foreach (var (id, at) in c.Retired) Exec(tx, "UPDATE conditions SET retired=$at WHERE id=$id", ("$id", id), ("$at", Ms(at)));
            foreach (var (name, group) in c.Groups)
                if (group is not { } g) Exec(tx, "DELETE FROM groups WHERE name=$name", ("$name", name));
                else Exec(tx, "INSERT OR REPLACE INTO groups(name, kinds, watches, from_start, lim, lease, start_at_commit, cursor, intercepts, declarer) "
                    + "VALUES ($name,$kinds,$watches,$start,$lim,$lease,$commit,$cursor,$intercepts,$declarer)",
                    ("$name", g.Name), ("$kinds", JsonSerializer.Serialize(g.Kinds.ToArray())), ("$watches", g.Watches), ("$start", g.FromStart ? 1 : 0),
                    ("$lim", g.Limit), ("$lease", (long)g.Lease.TotalMilliseconds), ("$commit", g.StartAtCommit), ("$cursor", g.FromStart ? null : g.Cursor),
                    ("$intercepts", g.Intercepts), ("$declarer", g.Declarer));
            foreach (var o in c.Opened)
                Exec(tx, "INSERT OR REPLACE INTO requests(seq, asker, about, pos, subject, deadline, holds, asking, lacking, taken, revision) "
                    + "VALUES ($seq,$asker,$about,$pos,$subject,$deadline,$holds,$asking,$lacking,$taken,$revision)",
                    ("$seq", o.Seq), ("$asker", o.Maker), ("$about", o.About), ("$pos", o.Pos), ("$subject", o.Subject), ("$deadline", Ms(o.Deadline)),
                    ("$holds", o.Holds), ("$asking", JsonSerializer.Serialize((o.Asking.IsDefault ? [] : o.Asking).Select(p => new[] { p.Rule, p.Level }))),
                    ("$lacking", JsonSerializer.Serialize(o.Lacking.IsDefault ? [] : o.Lacking.ToArray())), ("$taken", o.Taken ? 1 : 0), ("$revision", o.Revision));
            foreach (var (seq, ending) in c.Closed)
            {
                Exec(tx, "DELETE FROM requests WHERE seq=$seq", ("$seq", seq));
                Exec(tx, "INSERT INTO endings(seq, reply, word, reason, made) VALUES ($seq,$reply,$word,$reason,$made)",
                    ("$seq", seq), ("$reply", ending.Reply?.Seq), ("$word", ending.Word), ("$reason", ending.Reason), ("$made", ending.Made));
            }
            foreach (var (seq, group) in c.Offers)
                if (group is null) Exec(tx, "DELETE FROM offers WHERE seq=$seq", ("$seq", seq));
                else Exec(tx, "INSERT OR REPLACE INTO offers(seq, grp) VALUES ($seq,$grp)", ("$seq", seq), ("$grp", group));
            foreach (var (seq, change) in c.Amended)
                Exec(tx, "INSERT OR REPLACE INTO amended(seq, change) VALUES ($seq,$change)", ("$seq", seq), ("$change", change));
            WriteTakes(tx, c);
            foreach (var (group, pos, row) in c.Rows)
                if (row is null) Exec(tx, "DELETE FROM given_back WHERE grp=$grp AND pos=$pos", ("$grp", group), ("$pos", pos));
                else Exec(tx, "INSERT OR REPLACE INTO given_back(grp, pos, seq, attempts, retry) VALUES ($grp,$pos,$seq,$attempts,$retry)",
                    ("$grp", group), ("$pos", pos), ("$seq", row.Seq), ("$attempts", row.Attempts), ("$retry", Ms(row.NextAt)));
            tx.Commit();
        }
    }

    void WriteTakes(SqliteTransaction tx, Changes changes)
    {
        long issued = 0;
        foreach (var take in changes.Taken.Where(t => t.Recorded))
        {
            issued = Math.Max(issued, take.Receipt);
            Exec(tx, "INSERT INTO takes(receipt, grp, pos, seq, attempt, taker, until, started) "
                + "VALUES ($receipt,$grp,$pos,$seq,$attempt,$taker,$until,$started)",
                ("$receipt", take.Receipt), ("$grp", take.Group), ("$pos", take.Pos), ("$seq", take.Seq),
                ("$attempt", take.Attempt), ("$taker", take.Taker), ("$until", Ms(take.Until)), ("$started", take.Started));
        }
        if (issued > 0)
            Exec(tx, "INSERT OR REPLACE INTO meta(key, value) VALUES ('last_take', $n)", ("$n", issued));
        foreach (var receipt in changes.Started)
            Exec(tx, "UPDATE takes SET started=1 WHERE receipt=$receipt", ("$receipt", receipt));
        foreach (var take in changes.Held)
            Exec(tx, "UPDATE takes SET until=$until WHERE receipt=$receipt", ("$until", Ms(take.Until)), ("$receipt", take.Receipt));
        foreach (var take in changes.Untaken.Where(t => t.Recorded))
            Exec(tx, "DELETE FROM takes WHERE receipt=$receipt", ("$receipt", take.Receipt));
    }

    public Sent? Find(string key)
    {
        lock (use) return Rows("SELECT m.seq, d.outcome, d.error, d.made FROM messages m JOIN decisions d ON d.id = "
            + "(SELECT MIN(id) FROM decisions WHERE seq = m.seq) WHERE m.key = $key",
            r => new Sent(r.GetInt64(0), Verdicts(r.GetString(1)), S(r, 2), N(r, 3)), ("$key", key)).SingleOrDefault();
    }

    public Answer? Ending(long seq)
    {
        lock (use)
        {
            var end = Rows("SELECT reply, word, reason, made FROM endings WHERE seq=$seq",
                r => new { Reply = N(r, 0), Word = S(r, 1), Reason = S(r, 2), Made = N(r, 3) }, ("$seq", seq)).SingleOrDefault();
            if (end is null) return null;
            var reply = end.Reply is { } id ? Get(id) ?? throw new InvalidOperationException($"missing answer {id} to {seq}") : null;
            return new Answer(seq, reply, end.Word, end.Reason, null, end.Made);
        }
    }

    public Stored? Get(long seq)
    {
        lock (use)
        {
            // Whoever reads a conversation line by line asks this for each, so the statement is made once.
            if (get is null)
            {
                get = db.CreateCommand();
                get.CommandText = $"SELECT {Carried}, m.key, c.seq IS NOT NULL, m.subject, m.attrs, m.text, m.body FROM messages m {Changed} WHERE m.seq=$seq";
                get.Parameters.Add("$seq", SqliteType.Integer);
            }
            get.Parameters[0].Value = seq;
            using var r = get.ExecuteReader();
            if (!r.Read()) return null;
            var kept = ReadStored(r);
            return !r.GetBoolean(14) ? kept : kept with
            {
                Original = kept.Message with { Subject = r.GetString(15), Attrs = Attrs.FromJson(r.GetString(16)), Text = S(r, 17), Body = r.GetString(18) },
            };
        }
    }

    public void Dispose()
    {
        get?.Dispose();
        db.Dispose();
        SqliteConnection.ClearAllPools();
    }

    const string Columns = "seq, at, kind, sender, about, subject, re, request, deadline, due, attrs, text, body, key";
    // A message as it was admitted: its own content, or the content of the last change an interceptor made.
    const string Changed = "LEFT JOIN amended a ON a.seq = m.seq LEFT JOIN messages c ON c.seq = a.change";
    const string Carried = "m.seq, m.at, m.kind, m.sender, m.about, COALESCE(c.subject, m.subject), m.re, m.request, m.deadline, m.due, "
        + "COALESCE(c.attrs, m.attrs), CASE WHEN c.seq IS NULL THEN m.text ELSE c.text END, COALESCE(c.body, m.body)";
    const string Prefixed = Carried + ", NULL";

    static Stored ReadStored(SqliteDataReader r) => new(r.GetInt64(0), N(r, 3), Time(r.GetInt64(1)), new Message(r.GetString(2), r.GetString(5))
    {
        About = N(r, 4), Re = N(r, 6), Request = r.GetInt64(7) != 0, Deadline = T(r, 8), Due = T(r, 9), Attrs = Attrs.FromJson(r.GetString(10)),
        Text = S(r, 11), Body = r.GetString(12), Key = S(r, 13),
    });

    void Run(string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    object? Scalar(string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    void Exec(SqliteTransaction tx, string sql, params (string Name, object? Value)[] args)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    List<T> Rows<T>(string sql, Func<SqliteDataReader, T> read, params (string Name, object? Value)[] args)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        using var r = cmd.ExecuteReader();
        var all = new List<T>();
        while (r.Read()) all.Add(read(r));
        return all;
    }

    static Verdict Verdicts(string outcome) => outcome switch
    {
        "scheduled" => Verdict.Scheduled, "held" => Verdict.Held, "unread" => Verdict.Unread,
        "denied" => Verdict.Denied, _ => Verdict.Admitted,
    };

    static long? Ms(DateTimeOffset? t) => t?.ToUnixTimeMilliseconds();
    static DateTimeOffset Time(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);
    static long? N(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt64(i);
    static string? S(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    static DateTimeOffset? T(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : Time(r.GetInt64(i));
}
