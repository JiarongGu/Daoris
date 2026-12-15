using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Views;

/// <summary>Configuration's question, the gate ask and the held message are
/// three different sequences. Only a live take has a spendable version.</summary>
public sealed class PermissionReceipts(IStore store)
{
    sealed record Choices(string Kind, string Subject, string[] Doors, string? Once, string? Refuse,
        Dictionary<string, string>? Always, string? Session);

    static Words Always(string scope) => new("always", new Dictionary<string, string> { ["scope"] = scope });

    public static Permission Describe(WindowAsk card, Func<long, Stored?>? get = null)
    {
        var message = card.Message.Message;
        var asked = JsonSerializer.Deserialize<Choices>(message.Body, Messages.Json)!;
        var gate = message.Re is { } seq ? get?.Invoke(seq) : null;
        var held = gate?.Message.Re is { } input ? get?.Invoke(input) : null;
        List<Words> choices = [];
        if (asked.Once is not null) choices.Add(new("once"));
        if (asked.Refuse is not null) choices.Add(new("refuse"));
        if (asked.Always is not null)
            foreach (var scope in asked.Always.Keys) choices.Add(Always(scope));
        return new(card.Message.Seq, card.Version, asked.Kind, asked.Subject, asked.Doors, choices, message.Deadline,
            asked.Session ?? held?.Message.Subject, gate?.Seq, held?.Seq, held?.Message.Body);
    }

    public Permission Live(WindowAsk card) => Describe(card, store.Get);

    // Only unfinished receipts need an ending lookup on the next signal.
    readonly Dictionary<long, Permission> pending = [];
    readonly Dictionary<long, PermissionReceipt> receipts = [];
    readonly Dictionary<long, long> late = [];
    long lastCard, lastLate;
    public Task Changed => store.EndingsChanged;

    public PermissionReceipt[] Read()
    {
        foreach (var ask in store.Decided(ConfigurationService.Ask, "allowed", lastCard))
        {
            lastCard = ask.Seq;
            if (ask.Message.Re is null) continue;
            var card = Live(new(ask, 0, Task.CompletedTask)) with { Choices = [] };
            if (card.Gate is not null) pending.Add(card.Seq, card);
        }
        // A late answer has its own decision and cannot be the recorded reply.
        foreach (var answer in store.Decided(ConfigurationService.Answer, "late", lastLate))
        {
            lastLate = answer.Seq;
            if (answer.Message.Re is not { } request) continue;
            late[request] = answer.Seq;
            foreach (var item in receipts.Values.Where(r => r.Card.Seq == request || r.Card.Gate == request).ToList())
                receipts[item.Card.Seq] = item with { Late = answer.Seq };
        }
        foreach (var card in pending.Values.ToArray())
        {
            var gate = card.Gate!.Value;
            if (store.Ending(card.Seq) is not { } response) continue;
            var ending = store.Ending(gate);
            if (ending is not null) pending.Remove(card.Seq);
            var choice = Choice(response.Reply);
            var reply = ending?.Reply;
            var result = ending is null ? new Words("views.pending")
                : choice is { Key: "always" } && reply?.Message is { Text: null } && Choice(reply)?.Key == "once"
                    ? choice : Choice(reply) ?? new("views.ended");
            var evidence = late.GetValueOrDefault(card.Seq, late.GetValueOrDefault(gate));
            receipts[card.Seq] = new(card, result, reply?.Message.Text, evidence == 0 ? null : evidence, choice, ending?.Word);
        }
        return [.. receipts.Values.OrderByDescending(r => r.Card.Seq)];
    }

    static Words? Choice(Stored? response)
    {
        var attrs = response?.Message.Attrs;
        if (attrs?["answer"] is not Value.Text choice) return null;
        return choice.V == "always" && attrs["scope"] is Value.Text scope ? Always(scope.V) : new(choice.V);
    }
}
