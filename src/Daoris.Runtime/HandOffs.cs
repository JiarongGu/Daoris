using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>An agent's own hand-over (note 41): with hand_over it leaves the session's unfinished work, with what it did and what is
/// left, to another cast its role names in next. The move is the person's Move on the same plan, decided when the calling turn ends.
/// A cast is one provider and resolved model, whatever its account; one that has worked on the session is never handed to again,
/// so the work cannot go round between casts. Where none is left the tool is not offered, and a call is refused once, saying to finish.</summary>
static class HandOffs
{
    internal const string Door = Session.HandOver;

    /// <summary>The cast as a hand-over counts it: its provider and resolved model; accounts are not different skills.</summary>
    internal static (string? Provider, string? Model) Used(Cast cast, Card? card) =>
        (cast.Provider, card?.Resolve(cast.Model)?.Name ?? cast.Model);

    /// <summary>The casts that have worked on the session, every run of it, and the one about to.</summary>
    internal static HashSet<(string?, string?)> Worked(Session s, Cast? current, Func<Cast, Card?> describe)
    {
        var worked = s.Runs.Where(r => r.Summary is null).Select(r => r.Cast).ToList();
        if (s.Handed is { } earlier) worked.AddRange(earlier.Worked);
        if (current is not null) worked.Add(current);
        return [.. worked.Select(cast => Used(cast, describe(cast)))];
    }

    // Reapply today's role, including its account and effort. Yesterday's resolved account grants no pin.
    internal static Cast? Recipient(Cast target, Given role, Func<Cast, Card?> describe)
    {
        bool Same(Cast cast) => describe(cast) is { } card && Used(cast, card) == Used(target, card);
        if (Same(role.Cast)) return null;
        return role.Next.Select(c => role.Pinned ? Casting.Bind(role.Cast, c) : c)
            .FirstOrDefault(c => c is not null && Same(c));
    }

    /// <summary>The role's next casts a hand-over may name: with a driver, never one that has worked on the session.</summary>
    internal static ImmutableArray<Cast> Left(Session s, Given given, Cast? current, Func<Cast, Card?> describe)
    {
        var worked = Worked(s, current, describe);
        return [.. given.Next.Where(cast =>
        {
            var bound = given.Pinned && current is not null ? Casting.Bind(current, cast) : cast;
            return bound is not null && describe(bound) is { } card && !worked.Contains(Used(bound, card));
        })];
    }

    // A cast that already gave up the work must finish if the move fell through. It cannot offer it again,
    // even after a cold restart or a return from a failed preparation. The move itself still needs Left.
    internal static bool CanOffer(Session s, Given given, Cast current, Func<Cast, Card?> describe)
    {
        if (!given.Doors.ContainsKey(Door) || s.ReadOnly || Left(s, given, current, describe).IsEmpty) return false;
        var sender = Used(current, describe(current));
        return !s.Entries.Any(e => e.Call is { Door: Door, End: ActEnd.Done } && e.Act is { } act
            && s.Runs.Any(r => r.Run == act.Run && Used(r.Cast, describe(r.Cast)) == sender));
    }

    /// <summary>What a run is given: hand_over only where the role declares it and a cast is left to take the work.</summary>
    internal static Given Offering(Session s, Given given, Func<Cast, Card?> describe) =>
        CanOffer(s, given, given.Cast, describe) ? given : given with { Doors = given.Doors.Remove(Door) };

    /// <summary>The note a call leaves when it is taken: what happens and what the caller does next.</summary>
    internal const string Taken = "Handover requested. End this turn now. If no agent can take over you will be asked to finish the work.";

    internal static string None(string role) =>
        $"no other agent of the {role} role is left to take this work; finish it yourself and do not call {Door} again";

    /// <summary>The text of a call, or a JsonException for the driver to answer as a refusal.</summary>
    internal static void Check(JsonElement arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments.GetProperty("text").GetString()))
            throw new JsonException("hand_over needs text: what you did and what is left");
    }

    /// <summary>The hand-over the turn that ends made, by its text; none where it made none or it was refused.</summary>
    internal static string? Made(Session s, SessionFact.TurnEnded ended) =>
        s.Entries.LastOrDefault(e => e.Call is { Door: Door, End: ActEnd.Done } && e.Act is { } act && (act.Run, act.Turn) == (ended.Run, ended.Turn))
            is { Call.Input: { } input } ? Text(input) : null;

    static string? Text(string input)
    {
        try { return JsonElement.Parse(input).GetProperty("text").GetString(); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    /// <summary>The next input the receiving agent gets: its own word to go on with the note, which carries even where a provider
    /// cannot replay another's tool calls.</summary>
    internal static string Continue(Cast from, string text) =>
        $"continue\n\nThe agent before you ({from.Provider}{(from.Model is null ? "" : "/" + from.Model)}) handed this work over to you:\n{text}";
}
