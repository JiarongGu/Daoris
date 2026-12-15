using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Views;

/// <summary>Configuration's question, the gate ask and the held message are
/// three different sequences. Only a live take has a spendable version.</summary>
public sealed class PermissionReceipts(IRequestHistory history)
{
    static readonly RequestSelection Selection = new(
        Publisher: Attrs.None.With(Services.Attr, Services.Config),
        Kind: ConfigurationService.Ask,
        Answer: ConfigurationService.Answer,
        GroupPath: "$.session",
        Tail: 8);

    sealed record Choices(string Kind, string Subject, string[] Doors, string? Once, string? Refuse,
        Dictionary<string, string>? Always, string? Session);

    static Words Always(string scope) => new("always", new Dictionary<string, string> { ["scope"] = scope });

    static Choices? Decode(string body)
    {
        try
        {
            var asked = JsonSerializer.Deserialize<Choices>(body, Messages.Json);
            return asked is { Kind.Length: > 0, Subject: not null, Doors: not null }
                && asked.Doors.All(d => d is not null) ? asked : null;
        }
        catch (JsonException) { return null; }
    }

    static IReadOnlyList<Words> Offered(Choices asked)
    {
        List<Words> choices = [];
        if (asked.Once is not null) choices.Add(new("once"));
        if (asked.Refuse is not null) choices.Add(new("refuse"));
        if (asked.Always is not null)
            foreach (var scope in asked.Always.Keys) choices.Add(Always(scope));
        return choices;
    }

    Permission? Describe(RequestLink link)
    {
        if (history.Get(link.Seq)?.Message is not { } message || Decode(message.Body) is not { } asked) return null;
        if (history.Get(link.Ask)?.Message is not { Re: long input } gate || history.Get(input) is not { } held)
            return null;
        if (asked.Kind != held.Message.Kind || asked.Subject != held.Message.Subject ||
            gate.Subject != message.Subject || gate.Subject != asked.Subject) return null;

        return new Permission(
            Seq: link.Seq,
            Version: 0,
            Kind: asked.Kind,
            Subject: asked.Subject,
            Doors: asked.Doors,
            Choices: link.End is null ? Offered(asked) : [],
            Deadline: message.Deadline,
            Session: asked.Session ?? held.Message.Subject,
            Gate: link.Ask,
            Held: held.Seq,
            Input: held.Message.Body);
    }

    sealed record Item(RequestLink Link, Permission Card, PermissionReceipt? Receipt);
    Dictionary<long, Item> cards = [];
    public Task Changed { get; private set; } = Task.CompletedTask;

    public Permission[] Live(IEnumerable<WindowAsk> held)
    {
        var live = new List<Permission>();
        foreach (var take in held)
        {
            // Only a take of this open request supplies a spendable version.
            if (take.Closed.IsCompleted || !cards.TryGetValue(take.Message.Seq, out var item)) continue;
            if (item.Receipt is not null || item.Card.Gate != take.Message.Message.Re) continue;
            live.Add(item.Card with { Version = take.Version });
        }
        return [.. live.OrderBy(card => card.Deadline)];
    }

    public PermissionReceipt[] Read()
    {
        HashSet<long>? unreadable = null;
        while (true)
        {
            var (links, changed) = history.Read(Selection, unreadable);
            var next = Project(links);
            cards = next;
            if (next.Count == links.Count)
            {
                Changed = changed;
                return [.. links.Select(link => next[link.Seq].Receipt).OfType<PermissionReceipt>()];
            }

            // Valid JSON need not describe a card. Refill any places these
            // records occupied and arm only the final selection. The rejected
            // ids belong to this read alone.
            unreadable ??= [];
            foreach (var link in links)
                if (!next.ContainsKey(link.Seq)) unreadable.Add(link.Seq);
        }
    }

    Dictionary<long, Item> Project(IReadOnlyList<RequestLink> links)
    {
        var next = new Dictionary<long, Item>();
        foreach (var link in links)
        {
            // Unchanged links keep the same evidence, including an Always
            // scope's argument dictionary while the gate is pending.
            if (!cards.TryGetValue(link.Seq, out var item) || item.Link != link)
            {
                // The input and offered choices are immutable. An ending
                // only removes the buttons, and a late answer only adds evidence.
                var card = item?.Card ?? Describe(link);
                if (card is null) continue;
                if (link.End is not null && card.Choices.Count > 0) card = card with { Choices = [] };
                item = new(link, card, link.End is null ? null : Resolve(link, card));
            }
            next.Add(link.Seq, item);
        }
        return next;
    }

    PermissionReceipt Resolve(RequestLink link, Permission card)
    {
        var response = history.Ending(link.Seq)!;
        // An interrupted or withdrawn card has its own final word. The
        // gate can remain open for a replacement with another answer.
        if (response.Reply is null)
            return new(card, new("views.ended"), response.Reason, link.Late, null, response.Word);

        var choice = Choice(response.Reply);
        if (link.Resolution is null)
            return new(card, new("views.pending"), null, link.Late, choice, null);

        var ending = history.Ending(link.Ask)!;
        var reply = ending.Reply;
        var outcome = Choice(reply) ?? new("views.ended");
        if (choice is { Key: "always" } && reply?.Message.Text is null && outcome.Key == "once")
            outcome = choice;
        return new(card, outcome, reply?.Message.Text, link.Late, choice, ending.Word);
    }

    static Words? Choice(Stored? response)
    {
        var attrs = response?.Message.Attrs;
        if (attrs?["answer"] is not Value.Text choice) return null;
        return choice.V == "always" && attrs["scope"] is Value.Text scope ? Always(scope.V) : new(choice.V);
    }
}
