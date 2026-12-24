using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;

namespace Daoris.Views;

/// <summary>A card can end on its own. Only an answered card follows its gate.
/// Keep the ending's order when later evidence changes the row version.</summary>
sealed class PermissionReceipts
{
    public static readonly string[] Watched = [ConfigurationService.Ask, ConfigurationService.Grant, Kinds.RequestClosed, Kinds.RequestLate];
    readonly Dictionary<long, Permission> open = [];
    readonly Dictionary<long, long> gates = [];
    readonly Dictionary<long, Stored> early = [];
    readonly Dictionary<long, Row> rows = [];
    readonly Dictionary<StandingGrant, List<long>> standing = [];
    readonly SortedSet<(long Order, long Id)> endings = [];
    readonly Dictionary<string, Queue<long>> tails = [];
    readonly HashSet<long> pending = [];

    public int Count => rows.Count;
    public Row For(long card) => rows[card];
    public IEnumerable<long> OpenFor(string session) => open.Values.Where(c => c.Session == session).Select(c => c.Seq);
    public IEnumerable<Row> History => endings.Select(e => rows[e.Id]);
    public IEnumerable<Row> Shown(string place)
    {
        // Home keeps the latest one only while it can be news: not confirmed yet, or ended without the person's answer.
        if (place == "home") return History.Take(1).Where(r => r.Receipt is not { Choice: not null, DecidedAt: not null });
        // Stream paints only need this session's tail, even after a long history replay.
        var tail = tails.GetValueOrDefault(place);
        return pending.Where(id => $"session/{rows[id].Receipt!.Card.Session}" == place)
            .Concat(tail ?? []).Select(id => rows[id]).OrderByDescending(r => r.Evidence.Seq);
    }

    public void Settings(Read read, JsonElement body, SwitchFailure[] failures)
    {
        if (standing.Count == 0 || !body.TryGetProperty("grants", out var grants)) return;
        var now = grants.Deserialize<HashSet<StandingGrant>>(Messages.Json)!;
        var held = failures.SelectMany(f => f.Grants.Select(g => (Grant: g, Failure: f)))
            .ToLookup(p => p.Grant, p => new RetainedGrant(p.Grant.Door, p.Failure.Session, p.Failure.Reason));
        foreach (var (key, ids) in standing)
        {
            var removed = !now.Contains(key);
            var retained = removed ? held[key].ToArray() : [];
            var ended = removed && retained.Length == 0;
            foreach (var id in ids)
            {
                var row = rows[id];
                var receipt = row.Receipt!;
                if (!ended && receipt.Retained.Where(r => r.Door == key.Door).SequenceEqual(retained)) continue;
                var updated = receipt with { Retained = [.. receipt.Retained.Where(r => r.Door != key.Door), .. retained] };
                if (ended) updated = updated with { Revocations = [.. receipt.Revocations, new(key.Door, read.Message.Seq, read.Message.At)] };
                rows[id] = row with { Version = read.Pos, Receipt = updated };
            }
            if (ended) standing.Remove(key);
        }
    }

    /// <summary>The receipt a fact made or changed.</summary>
    public PermissionReceipt? Fold(Read read)
    {
        var message = read.Message.Message;
        if (message.Kind == ConfigurationService.Ask)
        {
            var offered = Permission.From(read.Message);
            open.Add(offered.Seq, offered);
            gates[offered.Gate!.Value] = offered.Seq;
            return null;
        }

        var link = message.Re!.Value;
        var id = gates.GetValueOrDefault(link, link);
        var prior = rows.GetValueOrDefault(id)?.Receipt;
        if (message.Kind is Kinds.RequestLate or ConfigurationService.Grant)
        {
            if (prior is null) return null;
            var updated = message.Kind == Kinds.RequestLate
                ? prior with { Late = long.Parse(message.Body, System.Globalization.CultureInfo.InvariantCulture) }
                : Grant(prior, read.Message);
            rows[id] = rows[id] with { Version = read.Pos, Receipt = updated };
            return updated;
        }

        PermissionReceipt receipt;
        if (id == link)
        {
            if (!open.Remove(id, out var card)) return null;
            var gate = card.Gate!.Value;
            var choice = message.Attrs["answer"] is Value.Text answer
                ? Permission.Scope(answer.V, (message.Attrs["scope"] as Value.Text)?.V) : null;
            receipt = new(card, new("views.pending"), message.Text, null, choice, null)
            {
                Author = message.Attrs["author"] is Value.Text by
                    ? Words.Author(Entry.Message, by.V, (message.Attrs[Services.SeatAttr] as Value.Text)?.V) : null,
                AnsweredAt = choice is null ? null : read.Message.At,
            };
            if (message.Body.Length > 0)
            {
                Unlink(card);
                var expired = message.Body == Kinds.TimedOut;
                receipt = receipt with { State = expired ? PermissionState.Expired : PermissionState.Ended,
                    Outcome = new(expired ? "views.timedOut" : "views.ended"), Word = message.Body, EndedAt = read.Message.At };
            }
            else if (early.Remove(gate, out var end)) receipt = Resolve(receipt, end);
        }
        else if (prior is null)
        {
            // Withdrawal can end the gate before the card's answer reaches configuration.
            early[link] = read.Message;
            return null;
        }
        else receipt = Resolve(prior, read.Message);

        Record(read, receipt);
        return receipt;
    }

    void Unlink(Permission card)
    {
        var gate = card.Gate!.Value;
        if (gates.GetValueOrDefault(gate) != card.Seq) return;
        gates.Remove(gate);
        early.Remove(gate);
    }

    void Record(Read read, PermissionReceipt receipt)
    {
        var (seq, _, at, message) = read.Message;
        var id = receipt.Card.Seq;
        if (rows.TryGetValue(id, out var previous)) endings.Remove((-previous.Evidence.Seq, id));
        endings.Add((-seq, id));
        rows[id] = new($"receipt/{id}", "receipt", read.Pos, receipt.Outcome, at, at, new(seq, message.Re)) { Receipt = receipt };
        if (receipt is { DecidedAt: null, EndedAt: null }) pending.Add(id);
        else
        {
            pending.Remove(id);
            var place = $"session/{receipt.Card.Session}";
            if (!tails.TryGetValue(place, out var tail)) tails[place] = tail = new();
            tail.Enqueue(id);
            if (tail.Count > 8) tail.Dequeue();
        }
    }

    PermissionReceipt Grant(PermissionReceipt receipt, Stored evidence)
    {
        var attrs = evidence.Message.Attrs;
        var scope = ((Value.Text)attrs["grant"]!).V;
        var applied = attrs["inForce"] is Value.Text("true");
        if (receipt.Card is { Role: { } role, Declarations: { } doors })
            foreach (var (door, approved) in doors)
            {
                var key = new StandingGrant(scope, role, door, approved);
                if (!standing.TryGetValue(key, out var ids)) standing[key] = ids = [];
                ids.Add(receipt.Card.Seq);
            }
        var effect = Permission.Scope(applied ? "views.allowedAlways" : "views.grantInactive", scope);
        return receipt with { Grant = effect, GrantedAt = evidence.At };
    }

    static PermissionReceipt Resolve(PermissionReceipt receipt, Stored row)
    {
        var end = row.Message;
        var attrs = end.Attrs;
        var (state, outcome) = attrs["answer"] switch
        {
            Value.Text("once" or "always") => attrs["verdict"] switch
            {
                Value.Text(nameof(Verdict.Admitted)) => (PermissionState.Allowed, "views.allowedOnce"),
                Value.Text(nameof(Verdict.Scheduled)) => (PermissionState.Allowed, "views.scheduled"),
                Value.Text(nameof(Verdict.Held)) => (PermissionState.Pending, "views.askedAgain"),
                Value.Text(nameof(Verdict.Unread)) => (PermissionState.Ended, "views.unread"),
                _ => (PermissionState.Refused, "views.denied"),
            },
            Value.Text("refuse") => (PermissionState.Refused, "views.declined"),
            _ => (PermissionState.Ended, "views.ended"),
        };
        return receipt with
        {
            State = state, Outcome = new(outcome), Text = end.Text ?? receipt.Text, DecidedAt = row.At, Word = end.Body.Length == 0 ? null : end.Body,
            Grant = attrs["changed"] is Value.Text("true") ? new("views.declarationChanged") : receipt.Grant,
        };
    }
}
