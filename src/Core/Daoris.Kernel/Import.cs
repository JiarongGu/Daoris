using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Daoris.Kernel;

/// <summary>What a text of the record becomes in the new home: the kind and the subject of the message it stands in, both empty for a text of the kernel's own state.</summary>
public delegate string RecordText(string kind, string subject, string text);

public sealed partial class SqliteStore
{
    /// <summary>The earliest version a person can bring into a new home. It has the columns of this one, so one statement reads both.</summary>
    public const int Importable = 42;

    /// <summary>A record of an earlier build, opened only to be brought into a new home (note 227). No start opens one.</summary>
    public static SqliteStore Earlier(string path) => new(path, Importable);

    /// <summary>Writes all of this record into a new one at <paramref name="path"/>, every message under its number. It is a restart to whoever opens that: what was
    /// answered, begun or given back stands as it stood. Each taking group is written as having read to the end, with what it had not read given back to it, and
    /// reads no kind until its service says which. A kind it did not read before so begins with what is sent from then on, and nothing is carried out twice.
    /// <paramref name="last"/> is what a service of the earlier home would have told before it closed, each fact under that service's name. No run is opened for it: one that ends
    /// before the services are back lets go of whatever they had begun.</summary>
    public void ImportInto(string path, RecordText moved, DateTimeOffset now, params IReadOnlyList<(string Service, Message Fact)> last)
    {
        lock (use)
        {
            var loaded = Load();
            var state = State.From(loaded);
            using (new SqliteStore(path)) { }
            db.CreateFunction<string?, string?, string?, string?>("moved",
                (kind, subject, text) => text is null ? null : moved(kind ?? "", subject ?? "", text), isDeterministic: true);
            using (var attach = db.CreateCommand())
            {
                attach.CommandText = "ATTACH $path AS fresh";
                attach.Parameters.AddWithValue("$path", path);
                attach.ExecuteNonQuery();
            }
            try
            {
                using var tx = db.BeginTransaction();
                Exec(tx, Everything, ("$last", loaded.LastPos));
                foreach (var group in state.Groups.Values.Where(g => g.Takes))
                    foreach (var (pos, row) in state.Rows(new(group.Name)).Where(r => r.Value.Attempts == 0))
                        Exec(tx, "INSERT INTO fresh.given_back(grp, pos, seq, attempts) VALUES ($grp,$pos,$seq,1)", ("$grp", group.Name), ("$pos", pos), ("$seq", row.Seq));
                tx.Commit();
            }
            finally { Run("DETACH fresh"); }
            var told = new Changes();
            foreach (var (service, fact) in last)
            {
                var by = state.Consumers.Values.Where(c => c.Parent is null && c.Attrs[Service.Attr] == Value.Of(service)).Max(c => c.Id);
                told.Messages.Add(new(++state.LastSeq, by, now, fact));
                told.Decisions.Add(new(state.LastSeq, now, "allowed", [], Pos: ++state.LastPos));
            }
            using var fresh = new SqliteStore(path);
            fresh.Commit(told);
            State.From(fresh.Load());
        }
    }

    const string Everything = """
        INSERT INTO fresh.messages SELECT seq, at, kind, sender, about, moved(kind, subject, subject), re, request, deadline, due, moved(kind, subject, attrs),
          moved(kind, subject, text), moved(kind, subject, body), moved(kind, subject, key) FROM main.messages;
        INSERT INTO fresh.decisions SELECT id, seq, at, outcome, by, approved, moved('', '', error), made, pos FROM main.decisions;
        INSERT INTO fresh.consumers SELECT id, parent, moved('', '', attrs), started, ended FROM main.consumers;
        INSERT INTO fresh.conditions SELECT id, effect, moved('', '', match), answers, expires, ask_for, moved('', '', origin), set_by, retired FROM main.conditions;
        INSERT INTO fresh.groups SELECT name, '[]', watches, from_start, lim, lease, start_at_commit, CASE WHEN watches=0 AND intercepts=0 THEN $last ELSE cursor END,
          intercepts, declarer FROM main.groups WHERE from_start=0;
        INSERT INTO fresh.requests SELECT seq, asker, about, pos, moved('', '', subject), deadline, holds, asking, lacking, taken, revision FROM main.requests;
        INSERT INTO fresh.endings SELECT seq, reply, word, moved('', '', reason), made FROM main.endings;
        INSERT INTO fresh.takes SELECT * FROM main.takes;
        INSERT INTO fresh.given_back SELECT * FROM main.given_back;
        INSERT INTO fresh.offers SELECT * FROM main.offers;
        INSERT INTO fresh.amended SELECT * FROM main.amended;
        INSERT INTO fresh.meta SELECT key, value FROM main.meta WHERE key <> 'version';
        """;
}
