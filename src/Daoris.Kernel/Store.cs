using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Daoris.Kernel;

/// <summary>A decision as the record keeps it: the message it is about, when, its outcome (`allowed`, `scheduled`, `held`, `released`, `fired`, `refused`, `denied`,
/// `timed_out`, `unanswered`, `cancelled`, `late`, `no_address`), the conditions that decided, the holders asked, why, and what a verb made. A message has one
/// decision at its send and one more each time it waited and was settled.</summary>
public sealed record DecisionRow(long Seq, DateTimeOffset At, string Outcome, ImmutableArray<long> By, string? Holders = null, string? Error = null, long? Made = null);

/// <summary>A message owed to a reader: how many times the reader gave it back, and when it may be handed over again (the reader said).</summary>
public sealed record PendingRow(string Reader, long Seq, int Attempts = 0, DateTimeOffset? NextAt = null);

/// <summary>A request not yet ended: who asked (none where it is the kernel's ask), whose it is to answer, by when; for an ask, the message it holds, the rules
/// its holder is asked for, and the levels of the chain no rule allowed; and whether it is taken (its act started, so a restart interrupts it).</summary>
public sealed record OpenRequest(long Seq, long? Asker, string Holder, string Subject, DateTimeOffset Deadline, long? Holds = null,
    ImmutableArray<long> Asking = default, ImmutableArray<long> Lacking = default, bool Taken = false, ImmutableArray<long> AskedAt = default);

/// <summary>What one batch writes, in one transaction: the facts (messages and decisions) and the kernel's state beside them.</summary>
public sealed class Changes
{
    public List<Stored> Messages { get; } = [];
    public List<DecisionRow> Decisions { get; } = [];
    public List<PendingRow> Pending { get; } = [];
    public List<(string Reader, long Seq)> Done { get; } = [];
    public List<OpenRequest> Opened { get; } = [];
    public List<long> Closed { get; } = [];
    public List<Principal> Principals { get; } = [];
    public List<Condition> Conditions { get; } = [];
    public List<(long Id, DateTimeOffset At)> Retired { get; } = [];
    public List<Address> Bound { get; } = [];

    public bool Empty => Messages.Count + Decisions.Count + Pending.Count + Done.Count + Opened.Count + Closed.Count + Principals.Count
        + Conditions.Count + Retired.Count + Bound.Count == 0;

    public void Add(Changes other)
    {
        Messages.AddRange(other.Messages); Decisions.AddRange(other.Decisions); Pending.AddRange(other.Pending); Done.AddRange(other.Done);
        Opened.AddRange(other.Opened); Closed.AddRange(other.Closed); Principals.AddRange(other.Principals);
        Conditions.AddRange(other.Conditions); Retired.AddRange(other.Retired); Bound.AddRange(other.Bound);
    }
}

/// <summary>Everything the kernel holds in memory, read at its open.</summary>
public sealed record Loaded(long LastSeq, long LastPrincipal, long LastCondition, IReadOnlyList<Principal> Principals, IReadOnlyList<Condition> Conditions,
    IReadOnlyList<Address> Addresses, IReadOnlyList<OpenRequest> Requests, IReadOnlyList<PendingRow> Pending, IReadOnlyList<Stored> Waiting,
    IReadOnlyDictionary<(long From, string Key), Sent> Keys, IReadOnlyDictionary<long, IReadOnlyList<string>> Approved);

/// <summary>The record's port: the facts and the kernel's state, one batch a transaction, and a message read back by its seq. Searching and folding the
/// record is a service's, outside the kernel.</summary>
public interface IStore : IDisposable
{
    Loaded Load();
    /// <summary>Writes the whole batch, or throws and writes nothing.</summary>
    void Commit(Changes changes);
    Stored? Get(long seq);
}

/// <summary>The record on SQLite (design 52): one database, WAL, every commit synced; messages and decisions append-only (triggers refuse a change), the kernel's
/// state in tables beside them changed only in the transaction of the message that changes it. One connection, its use serialised, holding the database
/// exclusively: one record has one kernel. `:memory:` for a test, a file in the home else.</summary>
public sealed class SqliteStore : IStore
{
    const int Version = 1;
    readonly SqliteConnection db;
    readonly Lock use = new();

    public SqliteStore(string path)
    {
        db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, DefaultTimeout = 1 }.ToString());
        try
        {
            db.Open();
            // held exclusively from the first write on: a second kernel on the same record fails here, before it loads anything
            Run("PRAGMA locking_mode=EXCLUSIVE; PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL;");
            Run(Schema);
            var version = Scalar("SELECT value FROM meta WHERE key='version'");
            if (version is null) Run($"INSERT INTO meta(key, value) VALUES ('version', '{Version}')");
            else if (Convert.ToInt32(version) != Version) throw new InvalidOperationException($"the record is version {version}; this kernel reads {Version}");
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
          recipient TEXT NOT NULL, subject TEXT NOT NULL, reply_to INTEGER, cause INTEGER, request INTEGER NOT NULL, deadline INTEGER, not_before INTEGER,
          attrs TEXT NOT NULL, text TEXT, body TEXT NOT NULL, access TEXT, key TEXT);
        CREATE TABLE IF NOT EXISTS decisions (id INTEGER PRIMARY KEY AUTOINCREMENT, seq INTEGER NOT NULL, at INTEGER NOT NULL, outcome TEXT NOT NULL,
          by TEXT NOT NULL, holders TEXT, error TEXT, made INTEGER);
        CREATE TRIGGER IF NOT EXISTS messages_kept BEFORE UPDATE ON messages BEGIN SELECT RAISE(ABORT, 'the record is append-only'); END;
        CREATE TRIGGER IF NOT EXISTS messages_stay BEFORE DELETE ON messages BEGIN SELECT RAISE(ABORT, 'the record is append-only'); END;
        CREATE TRIGGER IF NOT EXISTS decisions_kept BEFORE UPDATE ON decisions BEGIN SELECT RAISE(ABORT, 'the record is append-only'); END;
        CREATE TRIGGER IF NOT EXISTS decisions_stay BEFORE DELETE ON decisions BEGIN SELECT RAISE(ABORT, 'the record is append-only'); END;
        CREATE INDEX IF NOT EXISTS messages_to ON messages(recipient, subject, seq);
        CREATE INDEX IF NOT EXISTS messages_subject ON messages(subject, seq);
        CREATE INDEX IF NOT EXISTS messages_sender ON messages(sender, seq);
        CREATE INDEX IF NOT EXISTS messages_kind ON messages(kind, seq);
        CREATE INDEX IF NOT EXISTS messages_at ON messages(at);
        CREATE INDEX IF NOT EXISTS decisions_seq ON decisions(seq);
        CREATE UNIQUE INDEX IF NOT EXISTS messages_key ON messages(sender, key) WHERE key IS NOT NULL;
        CREATE TABLE IF NOT EXISTS principals (id INTEGER PRIMARY KEY, parent INTEGER, started_by INTEGER, name TEXT UNIQUE,
          attrs TEXT NOT NULL, started INTEGER NOT NULL, ended INTEGER);
        CREATE TABLE IF NOT EXISTS conditions (id INTEGER PRIMARY KEY, effect TEXT NOT NULL, holder TEXT, match TEXT NOT NULL,
          answers INTEGER, expires INTEGER, ask_for INTEGER, origin TEXT, set_by INTEGER, retired INTEGER);
        CREATE TABLE IF NOT EXISTS addresses (name TEXT PRIMARY KEY, holder TEXT NOT NULL, sink INTEGER NOT NULL, observes TEXT);
        CREATE TABLE IF NOT EXISTS requests (seq INTEGER PRIMARY KEY, asker INTEGER, holder TEXT NOT NULL, subject TEXT NOT NULL, deadline INTEGER NOT NULL, holds INTEGER,
          asking TEXT NOT NULL, lacking TEXT NOT NULL, taken INTEGER NOT NULL, asked_at TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS pending (reader TEXT NOT NULL, seq INTEGER NOT NULL, attempts INTEGER NOT NULL,
          next_at INTEGER, PRIMARY KEY (reader, seq));
        """;

    public Loaded Load()
    {
        lock (use)
        {
            var last = Convert.ToInt64(Scalar("SELECT COALESCE(MAX(seq), 0) FROM messages"));
            var lastPrincipal = Convert.ToInt64(Scalar("SELECT COALESCE(MAX(id), 0) FROM principals"));
            var lastCondition = Convert.ToInt64(Scalar("SELECT COALESCE(MAX(id), 0) FROM conditions"));
            var principals = Rows("SELECT id, parent, started_by, name, attrs, started, ended FROM principals", r => new Principal(r.GetInt64(0),
                N(r, 1), N(r, 2), S(r, 3), Attrs.FromJson(r.GetString(4)), Time(r.GetInt64(5)), T(r, 6)));
            var conditions = Rows("SELECT id, effect, holder, match, answers, expires, ask_for, origin, set_by FROM conditions WHERE retired IS NULL",
                r => new Condition(r.GetInt64(0), Enum.Parse<Effect>(r.GetString(1)), Rules.MatchFromJson(r.GetString(3)))
                {
                    Holder = S(r, 2), Answers = N(r, 4), Expires = T(r, 5), AskFor = N(r, 6) is { } ms ? TimeSpan.FromMilliseconds(ms) : null, Origin = S(r, 7),
                    SetBy = N(r, 8),
                });
            var addresses = Rows("SELECT name, holder, sink, observes FROM addresses", r => new Address(r.GetString(0), r.GetString(1), r.GetInt64(2) != 0,
                S(r, 3) is { } w ? JsonSerializer.Deserialize<Watch>(w) : null));
            var requests = Rows("SELECT seq, asker, holder, subject, deadline, holds, asking, lacking, taken, asked_at FROM requests", r => new OpenRequest(r.GetInt64(0),
                N(r, 1), r.GetString(2), r.GetString(3), Time(r.GetInt64(4)), N(r, 5), [.. JsonSerializer.Deserialize<long[]>(r.GetString(6))!],
                [.. JsonSerializer.Deserialize<long[]>(r.GetString(7))!], r.GetInt64(8) != 0, [.. JsonSerializer.Deserialize<long[]>(r.GetString(9))!]));
            var pending = Rows("SELECT reader, seq, attempts, next_at FROM pending", r => new PendingRow(r.GetString(0), r.GetInt64(1),
                (int)r.GetInt64(2), T(r, 3)));
            // what waits: a message an open ask holds, and a timer whose last decision scheduled it
            var waiting = Rows($"SELECT {Prefixed} FROM messages m WHERE m.seq IN (SELECT holds FROM requests WHERE holds IS NOT NULL) OR (m.not_before IS NOT NULL "
                + "AND (SELECT d.outcome FROM decisions d WHERE d.seq = m.seq ORDER BY d.id DESC LIMIT 1) = 'scheduled')", ReadStored);
            var keys = new Dictionary<(long, string), Sent>();
            foreach (var (from, key, sent) in Rows("SELECT m.sender, m.key, m.seq, d.outcome, d.error, d.made FROM messages m JOIN decisions d ON d.id = "
                + "(SELECT MIN(id) FROM decisions WHERE seq = m.seq) WHERE m.key IS NOT NULL AND m.sender IS NOT NULL", r => (r.GetInt64(0), r.GetString(1),
                    new Sent(r.GetInt64(2), Verdicts(r.GetString(3)), S(r, 4), N(r, 5)))))
                keys[(from, key)] = sent;
            // what a waiting timer's holders approved: its last decision scheduled it, and names the approvals
            var approved = Rows("SELECT m.seq, (SELECT d.holders FROM decisions d WHERE d.seq = m.seq ORDER BY d.id DESC LIMIT 1) FROM messages m WHERE m.not_before "
                + "IS NOT NULL AND (SELECT d.outcome FROM decisions d WHERE d.seq = m.seq ORDER BY d.id DESC LIMIT 1) = 'scheduled'", r => (Seq: r.GetInt64(0), Keys: S(r, 1)))
                .Where(a => a.Keys is { Length: > 0 }).ToDictionary(a => a.Seq, a => (IReadOnlyList<string>)a.Keys!.Split(','));
            return new Loaded(last, lastPrincipal, lastCondition, principals, conditions, addresses, requests, pending, waiting, keys, approved);
        }
    }

    public void Commit(Changes c)
    {
        lock (use)
        {
            using var tx = db.BeginTransaction(deferred: false);
            foreach (var m in c.Messages)
                Exec(tx, $"INSERT INTO messages({Columns}) VALUES ($seq,$at,$kind,$sender,$to,$subject,$reply,$cause,$request,$deadline,$nb,$attrs,$text,$body,$access,$key)",
                    ("$seq", m.Seq), ("$at", Ms(m.At)), ("$kind", m.Message.Kind), ("$sender", m.From), ("$to", m.Message.To), ("$subject", m.Message.Subject),
                    ("$reply", m.Message.ReplyTo), ("$cause", m.Message.Cause), ("$request", m.Message.Request ? 1 : 0), ("$deadline", Ms(m.Message.Deadline)),
                    ("$nb", Ms(m.Message.NotBefore)), ("$attrs", m.Message.Attrs.ToJson()), ("$text", m.Message.Text), ("$body", m.Message.Body),
                    ("$access", m.Message.Access is { } a ? JsonSerializer.Serialize(a.ToArray()) : null), ("$key", m.Message.Key));
            foreach (var d in c.Decisions)
                Exec(tx, "INSERT INTO decisions(seq, at, outcome, by, holders, error, made) VALUES ($seq,$at,$outcome,$by,$holders,$error,$made)", ("$seq", d.Seq),
                    ("$at", Ms(d.At)), ("$outcome", d.Outcome), ("$by", JsonSerializer.Serialize(d.By.IsDefault ? [] : d.By.ToArray())), ("$holders", d.Holders),
                    ("$error", d.Error), ("$made", d.Made));
            foreach (var a in c.Principals)
                Exec(tx, "INSERT OR REPLACE INTO principals(id, parent, started_by, name, attrs, started, ended) VALUES ($id,$parent,$by,$name,$attrs,$started,$ended)",
                    ("$id", a.Id), ("$parent", a.Parent), ("$by", a.StartedBy), ("$name", a.Name), ("$attrs", a.Attrs.ToJson()),
                    ("$started", Ms(a.Started)), ("$ended", Ms(a.Ended)));
            foreach (var x in c.Conditions)
                Exec(tx, "INSERT INTO conditions(id, effect, holder, match, answers, expires, ask_for, origin, set_by) VALUES ($id,$effect,$holder,$match,$answers,$expires,$ask,$origin,$by)",
                    ("$id", x.Id), ("$effect", x.Effect.ToString()), ("$holder", x.Holder), ("$match", Rules.MatchToJson(x.Match)),
                    ("$answers", x.Answers), ("$expires", Ms(x.Expires)), ("$ask", x.AskFor is { } t ? (long)t.TotalMilliseconds : null), ("$origin", x.Origin),
                    ("$by", x.SetBy));
            foreach (var (id, at) in c.Retired) Exec(tx, "UPDATE conditions SET retired=$at WHERE id=$id", ("$id", id), ("$at", Ms(at)));
            foreach (var b in c.Bound)
                Exec(tx, "INSERT OR REPLACE INTO addresses(name, holder, sink, observes) VALUES ($name,$holder,$sink,$observes)", ("$name", b.Name), ("$holder", b.Holder),
                    ("$sink", b.Sink ? 1 : 0), ("$observes", b.Observes is { } w ? JsonSerializer.Serialize(w) : null));
            foreach (var o in c.Opened)
                Exec(tx, "INSERT OR REPLACE INTO requests(seq, asker, holder, subject, deadline, holds, asking, lacking, taken, asked_at) "
                    + "VALUES ($seq,$asker,$holder,$subject,$deadline,$holds,$asking,$lacking,$taken,$at)",
                    ("$seq", o.Seq), ("$asker", o.Asker), ("$holder", o.Holder), ("$subject", o.Subject), ("$deadline", Ms(o.Deadline)), ("$holds", o.Holds),
                    ("$asking", JsonSerializer.Serialize(o.Asking.IsDefault ? [] : o.Asking.ToArray())),
                    ("$lacking", JsonSerializer.Serialize(o.Lacking.IsDefault ? [] : o.Lacking.ToArray())), ("$taken", o.Taken ? 1 : 0),
                    ("$at", JsonSerializer.Serialize(o.AskedAt.IsDefault ? [] : o.AskedAt.ToArray())));
            foreach (var seq in c.Closed) Exec(tx, "DELETE FROM requests WHERE seq=$seq", ("$seq", seq));
            foreach (var p in c.Pending)
                Exec(tx, "INSERT OR REPLACE INTO pending(reader, seq, attempts, next_at) VALUES ($reader,$seq,$attempts,$next)",
                    ("$reader", p.Reader), ("$seq", p.Seq), ("$attempts", p.Attempts), ("$next", Ms(p.NextAt)));
            foreach (var (reader, seq) in c.Done) Exec(tx, "DELETE FROM pending WHERE reader=$reader AND seq=$seq", ("$reader", reader), ("$seq", seq));
            tx.Commit();
        }
    }

    public Stored? Get(long seq)
    {
        lock (use) return Rows($"SELECT {Columns} FROM messages WHERE seq=$seq", ReadStored, ("$seq", seq)).FirstOrDefault();
    }

    public void Dispose()
    {
        db.Dispose();
        SqliteConnection.ClearAllPools();
    }

    const string Columns = "seq, at, kind, sender, recipient, subject, reply_to, cause, request, deadline, not_before, attrs, text, body, access, key";
    const string Prefixed = "m.seq, m.at, m.kind, m.sender, m.recipient, m.subject, m.reply_to, m.cause, m.request, m.deadline, m.not_before, m.attrs, m.text, m.body, m.access, m.key";

    static Stored ReadStored(SqliteDataReader r) => new(r.GetInt64(0), N(r, 3), Time(r.GetInt64(1)), new Message(r.GetString(2), r.GetString(4), r.GetString(5))
    {
        ReplyTo = N(r, 6), Cause = N(r, 7), Request = r.GetInt64(8) != 0, Deadline = T(r, 9), NotBefore = T(r, 10), Attrs = Attrs.FromJson(r.GetString(11)),
        Text = S(r, 12), Body = r.GetString(13), Access = S(r, 14) is { } a ? ImmutableArray.Create(JsonSerializer.Deserialize<string[]>(a)!) : null, Key = S(r, 15),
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
        "scheduled" => Verdict.Scheduled, "held" => Verdict.Held, "no_address" => Verdict.NoAddress,
        "denied" or "late" => Verdict.Denied, _ => Verdict.Delivered,
    };

    static long? Ms(DateTimeOffset? t) => t?.ToUnixTimeMilliseconds();
    static DateTimeOffset Time(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);
    static long? N(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt64(i);
    static string? S(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    static DateTimeOffset? T(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : Time(r.GetInt64(i));
}
