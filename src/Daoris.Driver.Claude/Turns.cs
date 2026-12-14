using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    TurnState turn;
    bool injected;
    bool finished;
    bool closesInjected;
    readonly ImmutableArray<Func<int, Report>>.Builder unnumbered = ImmutableArray.CreateBuilder<Func<int, Report>>();

    void SelectTurn(string type, JsonElement frame, string? parent)
    {
        var root = state.Turn;
        if (parent is null && type == "result")
        {
            var background = state.Injected;
            closesInjected = background != null && (background.InputUuid is { } job
                ? inputs.Contains(job)
                : state.FollowingInjected && inputs.IsEmpty);
            if (root?.InputUuid is { } prompt && inputs.Contains(prompt))
                turn = root;
            else
                turn = closesInjected ? background! : new(inputs.FirstOrDefault());
        }
        else if (parent is null && type is "assistant" or "stream_event")
        {
            if (root?.InputUuid is { } input && inputs.Contains(input)) turn = root;
            else if (!inputs.IsEmpty && !inputs.All(state.Offers.ContainsKey))
                turn = Background(inputs.FirstOrDefault());
        }
        if (type == "user" && parent is null && frame.TryGetProperty("origin", out var origin)
            && origin.ValueKind != JsonValueKind.Null && origin.Name("kind") != "human")
            turn = Background(frame.Optional("uuid"));

        injected = turn.Number is null && (state.FollowingInjected || type is "assistant" or "stream_event" or "result"
            or "user" or "rate_limit_event" || incoming?.ToolUseId != null);
        if (parent is null && type is "assistant" or "stream_event" or "user")
            state = state with { FollowingInjected = injected };
    }

    TurnState Background(string? input)
    {
        if (state.Injected is not { } current) return new(input);
        return current.InputUuid is null ? current with { InputUuid = input } : current;
    }

    void Emit(Report report)
    {
        if (injected) unnumbered.Add(_ => report);
        else reports.Add(report);
    }

    void Act(TurnState owner, string id, Func<ActId, Report> fact)
    {
        var run = state.Run;
        if (owner.Number is { } number) reports.Add(fact(new(run, number, id)));
        else unnumbered.Add(n => fact(new(run, n, id)));
    }

    Reading Publish(Protocol before)
    {
        if (finished)
        {
            if (closesInjected) state = state with { Injected = null, FollowingInjected = false };
            if (!injected) state = state with { Turn = null, FollowingInjected = state.Injected != null };
        }
        else if (turn.Number != null) state = state with { Turn = turn };
        else if (injected)
        {
            state = state with { Injected = turn };
            if (before.Turn is null) state = state with { FollowingInjected = true };
        }
        var separate = injected ? turn : closesInjected ? before.Injected : null;
        return new(state, reports.ToImmutable(), reply, incoming, before.SessionId is null ? state.SessionId : null,
            Injected: separate == null ? null : new(separate.InputUuid, unnumbered.ToImmutable()));
    }
}
