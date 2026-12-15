using Daoris.Configuration;
using Daoris.Kernel;
using Order = (long End, long Seq);

namespace Daoris.Views;

/// <summary>Admission comes from the window watch. Only open requests and
/// outstanding takes can change without another admission.</summary>
public sealed class PermissionReceipts(IRequestHistory history, Func<Message, WindowCard> decode)
{
    sealed record Pending(Permission Card, Order? Position, Task Changed);
    readonly Lock gate = new();
    readonly Dictionary<long, Pending> waiting = [];
    readonly Dictionary<string, SortedSet<Order>> tails = [];
    readonly SortedDictionary<Order, PermissionReceipt> receipts = new(Comparer<Order>.Create((a, b) => b.CompareTo(a)));
    TaskCompletionSource admitted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Task? changed;

    static Words Always(string scope) => new("always", new Dictionary<string, string> { ["scope"] = scope });

    internal void Admit(Stored row)
    {
        var asked = decode(row.Message);
        lock (gate)
        {
            // A live take can precede this watch row during recovery.
            if (waiting.ContainsKey(row.Seq)) return;
            Include(row, asked);
            admitted.TrySetResult();
        }
    }

    void Include(Stored row, WindowCard asked)
    {
        var ask = row.Message.Re!.Value;
        var held = history.Get(history.Get(ask)!.Message.Re!.Value)!;
        Refresh(new(row.Seq, 0, asked.Kind, asked.Subject, asked.Doors,
            [.. asked.Offered().Select(o => o.Scope is null ? new Words(o.Answer) : Always(o.Scope))],
            row.Message.Deadline, asked.Session ?? held.Message.Subject, ask, held.Seq, held.Message.Body));
    }

    public (Permission[] Cards, PermissionReceipt[] Receipts, Task Changed) Read(IEnumerable<WindowAsk> held)
    {
        lock (gate)
        {
            foreach (var item in waiting.Values.Where(w => w.Changed.IsCompleted).ToArray())
            {
                waiting.Remove(item.Card.Seq);
                if (item.Position is { } was) receipts.Remove(was);
                Refresh(item.Card);
                admitted.TrySetResult();
            }
            List<Permission> live = [];
            foreach (var take in held)
            {
                if (take.Closed.IsCompleted) continue;
                var row = take.Message;
                if (!waiting.ContainsKey(row.Seq))
                {
                    Include(row, decode(row.Message));
                    admitted.TrySetResult();
                }
                if (waiting.GetValueOrDefault(row.Seq) is { Position: null } open)
                    live.Add(open.Card with { Version = take.Version });
            }

            if (admitted.Task.IsCompleted)
            {
                admitted = new(TaskCreationOptions.RunContinuationsAsynchronously);
                changed = null;
            }
            changed ??= waiting.Count == 0 ? admitted.Task : Task.WhenAny(waiting.Values.Select(w => w.Changed).Append(admitted.Task));
            return ([.. live.OrderBy(card => card.Deadline)], [.. receipts.Values], changed);
        }
    }

    void Refresh(Permission card)
    {
        var link = history.Link(card.Seq);
        if (link.End is not long end)
        {
            waiting[card.Seq] = new(card, null, link.Changed!);
            return;
        }

        card = card with { Choices = [] };
        var response = history.Ending(card.Seq)!;
        // A withdrawal or interruption belongs to this card even if a
        // replacement goes on to answer the same gate ask.
        var ask = response.Reply is null ? null : history.Link(link.Re!.Value);
        Order position = (ask?.End ?? end, card.Seq);
        if (ask is not { End: null })
        {
            if (!tails.TryGetValue(card.Session!, out var tail)) tails[card.Session!] = tail = [];
            if (tail.Add(position) && tail.Count > 8)
            {
                var oldest = tail.Min;
                tail.Remove(oldest);
                receipts.Remove(oldest);
                waiting.Remove(oldest.Seq);
                if (oldest == position) return;
            }
        }

        var late = ask?.Late is long seq && seq > (link.Late ?? 0) ? seq : link.Late;
        receipts[position] = Resolve(card, response, ask, late);
        var next = link.Changed is { } first && ask?.Changed is { } second
            ? Task.WhenAny(first, second) : link.Changed ?? ask?.Changed;
        if (next is not null) waiting[card.Seq] = new(card, position, next);
    }

    PermissionReceipt Resolve(Permission card, Answer response, RequestLink? ask, long? late)
    {
        if (response.Reply is null)
            return new(card, new("views.ended"), response.Reason, late, null, response.Word);

        var choice = Choice(response.Reply);
        if (ask!.End is null)
            return new(card, new("views.pending"), null, late, choice, null);

        var ending = history.Ending(card.Gate!.Value)!;
        var reply = ending.Reply;
        // The recorded choice names the button. The gate's reply says what took effect.
        Words outcome = Choice(reply)?.Key switch
        {
            "once" when choice?.Key == "always" && reply?.Message.Text is null => new("views.allowedAlways", choice.Args),
            "once" => new("views.allowedOnce"),
            "refuse" => new("views.declined"),
            _ => new("views.ended"),
        };
        return new(card, outcome, reply?.Message.Text, late, choice, ending.Word);
    }

    static Words? Choice(Stored? response)
    {
        var attrs = response?.Message.Attrs;
        if (attrs?["answer"] is not Value.Text choice) return null;
        return choice.V == "always" && attrs["scope"] is Value.Text scope ? Always(scope.V) : new(choice.V);
    }
}
