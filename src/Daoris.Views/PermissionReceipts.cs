using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Views;

/// <summary>A card can end on its own. Only an answered card follows its gate.
/// Keep the ending's order when later evidence changes the row version.</summary>
sealed class PermissionReceipts
{
    public static readonly string[] Watched = [ConfigurationService.Ask, ConfigurationService.Grant, Kinds.RequestClosed, Kinds.RequestLate];
    readonly Dictionary<long, Permission> open = [];
    readonly Dictionary<long, long> gates = [];
    readonly Dictionary<long, Message> early = [];
    readonly Dictionary<long, Row> rows = [];
    readonly Dictionary<string, Queue<long>> tails = [];

    public IEnumerable<Row> Shown(string place)
    {
        var ordered = rows.Values.Where(r => place == "home" || $"session/{r.Receipt!.Card.Session}" == place)
            .OrderByDescending(r => r.Evidence.Seq);
        return place == "home" ? ordered.Take(1) : ordered;
    }

    public bool Fold(Read read)
    {
        var message = read.Message.Message;
        if (message.Kind == ConfigurationService.Ask) return Open(read);

        var link = message.Re!.Value;
        var id = gates.GetValueOrDefault(link, link);
        var prior = rows.GetValueOrDefault(id)?.Receipt;
        if (message.Kind is Kinds.RequestLate or ConfigurationService.Grant)
        {
            if (prior is null) return false;
            var updated = message.Kind == Kinds.RequestLate
                ? prior with { Late = long.Parse(message.Body, System.Globalization.CultureInfo.InvariantCulture) }
                : prior with { Grant = GrantEffect(message.Attrs) };
            rows[id] = rows[id] with { Version = read.Pos, Receipt = updated };
            return true;
        }

        PermissionReceipt receipt;
        if (id == link)
        {
            if (!open.Remove(id, out var card)) return false;
            var gate = card.Gate!.Value;
            var choice = message.Attrs["answer"] is Value.Text answer
                ? Permission.Scope(answer.V, (message.Attrs["scope"] as Value.Text)?.V) : null;
            receipt = new(card, new("views.pending"), null, null, choice, null);
            if (message.Body.Length > 0)
            {
                Unlink(card);
                receipt = receipt with { Outcome = new("views.ended"), Word = message.Body };
            }
            else if (early.Remove(gate, out var end)) receipt = Resolve(receipt, end);
        }
        else if (prior is null)
        {
            // Withdrawal can end the gate before the card's answer reaches configuration.
            early[link] = message;
            return false;
        }
        else receipt = Resolve(prior, message);

        return Record(read, receipt);
    }

    bool Open(Read read)
    {
        var card = Permission.From(read.Message);
        var gate = card.Gate!.Value;
        open.Add(card.Seq, card);
        var previous = gates.GetValueOrDefault(gate);
        gates[gate] = card.Seq;
        // A restart can lose the carry after the window answered. The replacement
        // is the first evidence that the old choice can no longer settle this gate.
        if (rows.GetValueOrDefault(previous)?.Receipt is not { Outcome.Key: "views.pending" } pending) return false;
        return Record(read, pending with { Outcome = new("views.superseded") });
    }

    void Unlink(Permission card)
    {
        var gate = card.Gate!.Value;
        if (gates.GetValueOrDefault(gate) != card.Seq) return;
        gates.Remove(gate);
        early.Remove(gate);
    }

    bool Record(Read read, PermissionReceipt receipt)
    {
        var (seq, _, at, message) = read.Message;
        var id = receipt.Card.Seq;
        rows[id] = new($"receipt/{id}", "receipt", read.Pos, receipt.Outcome, at, at, new(seq, message.Re)) { Receipt = receipt };
        if (receipt.Outcome.Key == "views.pending") return true;
        var session = receipt.Card.Session!;
        if (!tails.TryGetValue(session, out var tail)) tails[session] = tail = new();
        tail.Enqueue(id);
        if (tail.Count > 8)
        {
            var expired = tail.Dequeue();
            if (rows.Remove(expired, out var old)) Unlink(old.Receipt!.Card);
        }
        return true;
    }

    static Words GrantEffect(Attrs attrs)
    {
        var scope = ((Value.Text)attrs["grant"]!).V;
        var applied = attrs["inForce"] is Value.Text("true");
        return Permission.Scope(applied ? "views.allowedAlways" : "views.grantInactive", scope);
    }

    static PermissionReceipt Resolve(PermissionReceipt receipt, Message end)
    {
        var attrs = end.Attrs;
        var outcome = attrs["answer"] switch
        {
            Value.Text("once") => attrs["verdict"] switch
            {
                Value.Text(nameof(Verdict.Admitted)) => new Words("views.allowedOnce"),
                Value.Text(nameof(Verdict.Scheduled)) => new("views.scheduled"),
                Value.Text(nameof(Verdict.Held)) => new("views.askedAgain"),
                Value.Text(nameof(Verdict.Unread)) => new("views.unread"),
                _ => new("views.denied"),
            },
            Value.Text("refuse") => new("views.declined"),
            _ => new Words("views.ended"),
        };
        return receipt with
        {
            Outcome = outcome, Text = end.Text, Word = end.Body.Length == 0 ? null : end.Body,
            Grant = attrs["changed"] is Value.Text("true") ? new("views.declarationChanged") : receipt.Grant,
        };
    }
}
