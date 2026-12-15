using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Views;

/// <summary>A card can end on its own. Only an answered card follows its gate.
/// Keep the ending's order when later evidence changes the row version.</summary>
sealed class PermissionReceipts
{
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
        var (seq, _, at, message) = read.Message;
        if (message.Kind == ConfigurationService.Ask)
        {
            var card = Permission.From(read.Message);
            open.Add(seq, card);
            gates[card.Gate!.Value] = seq;
            return false;
        }

        var link = message.Re!.Value;
        var id = gates.GetValueOrDefault(link, link);
        var prior = rows.GetValueOrDefault(id)?.Receipt;
        if (message.Kind == Kinds.RequestLate)
        {
            if (prior is null) return false;
            var late = long.Parse(message.Body, System.Globalization.CultureInfo.InvariantCulture);
            rows[id] = rows[id] with { Version = read.Pos, Receipt = prior with { Late = late } };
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
                gates.Remove(gate);
                early.Remove(gate);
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

        rows[id] = new($"receipt/{id}", "receipt", read.Pos, receipt.Outcome, at, at, new(seq, link)) { Receipt = receipt };
        if (receipt.Outcome.Key == "views.pending") return true;
        var session = receipt.Card.Session!;
        if (!tails.TryGetValue(session, out var tail)) tails[session] = tail = new();
        tail.Enqueue(id);
        if (tail.Count > 8)
        {
            var expired = tail.Dequeue();
            if (rows.Remove(expired, out var old)) gates.Remove(old.Receipt!.Card.Gate!.Value);
        }
        return true;
    }

    static PermissionReceipt Resolve(PermissionReceipt receipt, Message end)
    {
        var attrs = end.Attrs;
        var outcome = attrs["answer"] switch
        {
            Value.Text("once") when attrs["changed"] is Value.Text("true") => new("views.declarationChanged"),
            Value.Text("once") when attrs["grant"] is Value.Text grant =>
                Permission.Scope(attrs["inForce"] is Value.Text("true") ? "views.allowedAlways" : "views.grantInactive", grant.V),
            Value.Text("once") => new("views.allowedOnce"),
            Value.Text("refuse") => new("views.declined"),
            _ => new Words("views.ended"),
        };
        return receipt with { Outcome = outcome, Text = end.Text, Word = end.Body.Length == 0 ? null : end.Body };
    }
}
